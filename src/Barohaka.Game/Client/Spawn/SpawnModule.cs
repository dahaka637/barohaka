using System.Globalization;
using Barohaka.Core.Settings;
using Barohaka.Core.Spawning;
using Barohaka.Localization;
using Barohaka.Rendering;
using Barohaka.Runtime;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Barohaka.Spawn;

/// <summary>
/// The item catalogue and the loadouts (its key in a round, F3 by default; Shift+F3 keeps the console), in a window drawn in the mod's own look
/// (<see cref="SpawnWindow"/>): the catalogue (<see cref="CatalogPage"/>) and the loadouts (<see cref="LoadoutPage"/>),
/// whose state survives closing and reopening. Singleplayer pauses while it is open and uses the game's spawn queue (items
/// placed in a submarine land in it; radios get the player's team); in multiplayer the request is Barohaka's own
/// <c>f3spawn</c> console command (<see cref="SpawnProtocol"/>; the game's <c>spawnitem</c> is a cheat a server refuses
/// without "enablecheats"), decided by the server's permissions, and the server's answer shows in the status line
/// (docs/adr/0011). The character takes no input while it is open or placing.
/// </summary>
internal sealed class SpawnModule(ClientContext context) : Module, IUpdates, ICursorHook, IDrawsHudOverlay, IGuiLayer, IConsoleToggle
{
    private static readonly Type? ConsoleType = AccessTools.TypeByName("Barotrauma.DebugConsole");
    private static readonly System.Reflection.FieldInfo? PausedField = ConsoleType is null ? null : AccessTools.Field(ConsoleType, "Paused");
    private static readonly System.Reflection.MethodInfo? ConsoleOpenGetter = ConsoleType is null ? null : AccessTools.PropertyGetter(ConsoleType, "IsOpen");

    /// <summary>How long the server has to answer a request, seconds.</summary>
    private const double ReplySeconds = 5;

    /// <summary>The console members bound here (the game keeps its console internal); the game tests check them.</summary>
    internal static IEnumerable<(string Name, System.Reflection.MemberInfo? Member)> Targets()
    {
        yield return ("DebugConsole.Paused", PausedField);
        yield return ("DebugConsole.IsOpen", ConsoleOpenGetter);
    }

    private SpawnWindow? window;
    private Input.Binding? menuKey;
    private bool pausedByMenu, wasPaused;

    private ItemPrefab? placing;
    private int placingAmount;

    // The last multiplayer request: its ticket (0: none waiting) and when it went.
    private int ticket, pendingTicket;
    private double pendingSince;
    private ItemPrefab? placingHintFor;
    private int placingHintVersion = -1;
    private string placingHint = "";

    public override string Name => "spawn";

    public override bool IsWanted(BarohakaSettings settings) => settings.General.Spawn;

    internal bool IsOpen => window?.IsOpen == true;

    private SpawnWindow Window => window ??= new SpawnWindow(context, (item, amount, atCursor) => Guarded(() => Spawn(item, amount, atCursor)), Close);

    protected internal override void OnDisable()
    {
        Close();
        placing = null;
        window?.Discard();
    }

    protected internal override void OnRoundChanged()
    {
        Close();
        placing = null;
    }

    private Input.Binding MenuKey => menuKey = Input.Binding.Track(menuKey, context.Settings.Current.Spawn.MenuBinding);

    /// <summary>
    /// The console's own key (F3, which opens it unless Ctrl is held): a menu key on it is read in the console's toggle,
    /// which it would otherwise open too; any other key is read every frame (<see cref="AddToGuiUpdateList"/>).
    /// </summary>
    private static bool OnConsoleKey(Core.Settings.KeyChord chord) =>
        chord.Key == nameof(Keys.F3) && !chord.Modifiers.HasFlag(Core.Settings.KeyModifiers.Ctrl);

    /// <summary>
    /// The menu's key when it is the console's (F3): taken with exactly its modifiers held (Shift+F3 still opens the
    /// console). Outside a round, without a character or in the free camera, the console keeps the key.
    /// </summary>
    public bool ConsumeConsoleToggle()
    {
        Input.Binding key = MenuKey;
        if (!OnConsoleKey(key.Chord) || !PlayerInput.KeyHit(Keys.F3) || Input.Binding.Held() != key.Chord.Modifiers || !InRound)
        {
            return false;
        }
        Toggle();
        return true;
    }

    private bool InRound => Screen.Selected == GameMain.GameScreen && Character.Controlled is not null && !context.FreeCameraActive;

    private void Toggle()
    {
        placing = null;
        if (IsOpen)
        {
            Close();
        }
        else if (!ConsoleOpen && !GUI.PauseMenuOpen && !GUI.SettingsMenuOpen && Input.InputGuard.Window is null)
        {
            Open();
        }
    }

    /// <summary>
    /// The open window's own logic runs here, every frame, before the game's GUI: in singleplayer the window pauses the
    /// game, and a paused game still builds its GUI each frame but no longer updates the screen (so <see cref="Update"/> stops).
    /// A menu key other than the console's is read here too, for the same reason.
    /// </summary>
    public void AddToGuiUpdateList()
    {
        Input.Binding key = MenuKey;
        if (key.Pressed() && !OnConsoleKey(key.Chord) && InRound && !(Input.InputGuard.Typing && !key.IsMouse))
        {
            Toggle();
        }
        if (!IsOpen)
        {
            return;
        }
        if (ConsoleOpen || GUI.PauseMenuOpen || GUI.SettingsMenuOpen || Character.Controlled is null
            || PlayerInput.KeyHit(Keys.Escape) && !Window.Escape())
        {
            Close();
            return;
        }
        Character.DisableControls = true;
        try
        {
            Window.Update();
        }
        catch (Exception e)
        {
            // The window's actions run here: a failure closes it (and unpauses the game) before it reaches the breaker,
            // never leaving a paused game with nothing on screen.
            Close();
            context.ReportFailure(this, e);
            return;
        }
        if (IsOpen)
        {
            Window.AddToGuiUpdateList();
        }
    }

    public void Update(float deltaTime)
    {
        if (pendingTicket != 0)
        {
            CheckServerReply();
        }
        else
        {
            // Answers to nothing waiting (older requests). Clear replaces the queue's segment even when empty: asked first.
            if (!SpawnReplies.IsEmpty)
            {
                SpawnReplies.Clear();
            }
        }
        window?.Loadouts.Poll(); // a loadout's answer may come after the window closed
        if (placing is null)
        {
            return;
        }
        Character.DisableControls = true;
        if (Character.Controlled is null || PlayerInput.SecondaryMouseButtonClicked() || PlayerInput.KeyHit(Keys.Escape) || GUI.PauseMenuOpen)
        {
            placing = null;
            return;
        }
        if (PlayerInput.PrimaryMouseButtonClicked() && GUI.MouseOn is null)
        {
            Request(placing, placingAmount, atCursor: true);
            placing = null;
        }
    }

    public void AfterLocalCursor(Character character)
    {
        // While placing, clicks belong to the placement, not to the character's hands.
        if (placing is not null && character == Character.Controlled)
        {
            character.ClearInputs();
        }
    }

    public void DrawHudOverlay(SpriteBatch spriteBatch, Camera cam)
    {
        if (placing is null)
        {
            return;
        }
        float s = Draw.Scale;
        Vector2 mouse = PlayerInput.MousePosition;
        Sprite? icon = placing.InventoryIcon ?? placing.Sprite;
        if (icon is not null)
        {
            float scale = MathF.Min(48f * s / MathF.Max(icon.size.X, icon.size.Y), 1.5f);
            icon.Draw(spriteBatch, mouse, IconColor(placing) * 0.75f, icon.size / 2f, 0f, scale);
        }
        if (placingHintFor != placing || placingHintVersion != Texts.Localizer.Version)
        {
            placingHint = Format("spawn.placing", DisplayName(placing));
            placingHintFor = placing;
            placingHintVersion = Texts.Localizer.Version;
        }
        Draw.Text(spriteBatch, GUIStyle.SmallFont, placingHint, mouse + new Vector2(0f, 34f * s), Theme.Ink, new Vector2(0.5f, 0f), context.TextCache.Measure(placingHint));
    }

    // The server's answers as they reach the console (DebugConsole.NewMessage, on any thread), the catalogue's and the
    // loadouts' apart; drained on the main thread by whoever waits for one.
    internal static readonly System.Collections.Concurrent.ConcurrentQueue<string> SpawnReplies = new(), LoadoutReplies = new();

    /// <summary>DebugConsole.NewMessage postfix: keeps the server's answers for the menu.</summary>
    internal static void Heard(string? line)
    {
        if (line is null)
        {
            return;
        }
        if (line.StartsWith(SpawnProtocol.ReplyPrefix, StringComparison.Ordinal) && SpawnReplies.Count < 32)
        {
            SpawnReplies.Enqueue(line);
        }
        else if (line.StartsWith(Core.Loadouts.LoadoutProtocol.ReplyPrefix, StringComparison.Ordinal) && LoadoutReplies.Count < 32)
        {
            LoadoutReplies.Enqueue(line);
        }
    }

    private static bool ConsoleOpen => ConsoleOpenGetter?.Invoke(null, null) is true;

    internal static string DisplayName(ItemPrefab item) => string.IsNullOrWhiteSpace(item.Name.Value) ? item.Identifier.Value : item.Name.Value;

    internal static Color IconColor(ItemPrefab item) => item.InventoryIcon is not null ? item.InventoryIconColor : item.SpriteColor;

    private void Open()
    {
        Window.Open(Texts.Get(GameMain.Client is null ? "spawn.status.sp" : "spawn.status.mp"));
        Input.InputGuard.Window = this;
        // Pause in singleplayer, as the predecessor did: nothing happens to the crew while choosing. Only once the window
        // is up: a window that failed to open must not leave the game paused with nothing on screen.
        if (GameMain.Client is null && PausedField is not null && !pausedByMenu)
        {
            wasPaused = PausedField.GetValue(null) is true;
            PausedField.SetValue(null, true);
            pausedByMenu = true;
        }
    }

    private void Close()
    {
        window?.Close();
        if (Input.InputGuard.Window == this)
        {
            Input.InputGuard.Window = null;
        }
        if (pausedByMenu && PausedField is not null)
        {
            PausedField.SetValue(null, wasPaused);
        }
        pausedByMenu = false;
    }

    /// <summary>From the catalogue: places the items with the next click (the window closes), or asks for them at once.</summary>
    private void Spawn(ItemPrefab item, int amount, bool atCursor)
    {
        amount = Math.Clamp(amount, 1, SpawnSettings.MaxQuantity);
        if (amount != context.Settings.Current.Spawn.Quantity)
        {
            context.Settings.Update(s => s.Spawn.Quantity = amount);
        }
        if (atCursor)
        {
            placing = item;
            placingAmount = amount;
            Close();
            return;
        }
        Request(item, amount, atCursor: false);
    }

    /// <summary>Creates the items (singleplayer) or asks the server for them with its own command and permissions.</summary>
    private void Request(ItemPrefab prefab, int amount, bool atCursor)
    {
        Character? me = Character.Controlled;
        if (me is null || !atCursor && me.Inventory is null)
        {
            SetStatus(Texts.Get("spawn.noCharacter"));
            return;
        }
        if (GameMain.Client is { } client)
        {
            if (!client.IsServerOwner && !client.HasConsoleCommandPermission(SpawnProtocol.Command.ToIdentifier()))
            {
                SetStatus(Format("spawn.noPermission", client.Name));
                return;
            }
            var request = new SpawnRequest(prefab.Identifier.Value, atCursor ? SpawnDestination.Cursor : SpawnDestination.Inventory, amount, ++ticket);
            if (!SpawnProtocol.TryBuild(request, out string command))
            {
                SetStatus(Format("spawn.server.unknown", prefab.Identifier.Value));
                return;
            }
            // The game sends the cursor's world position with the command: a placement lands where the player clicked.
            client.SendConsoleCommand(command);
            pendingTicket = request.Ticket;
            pendingSince = Timing.TotalTime;
            SetStatus(Format("spawn.sent", amount, DisplayName(prefab)));
            return;
        }
        if (Entity.Spawner is not { Removed: false } spawner)
        {
            SetStatus(Texts.Get("spawn.noSpawner"));
            return;
        }
        Vector2 cursor = GameMain.GameScreen.Cam.ScreenToWorld(PlayerInput.MousePosition);
        Submarine? inside = Hull.FindHull(cursor)?.Submarine;
        for (int i = 0; i < amount; i++)
        {
            if (!atCursor)
            {
                // Radios and other wireless items work for the player's team, as when the game hands them out.
                spawner.AddItemToSpawnQueue(prefab, me.Inventory, onSpawned: spawned =>
                {
                    foreach (WifiComponent wifi in spawned.GetComponents<WifiComponent>())
                    {
                        wifi.TeamID = me.TeamID;
                    }
                });
            }
            else if (inside is null)
            {
                spawner.AddItemToSpawnQueue(prefab, cursor);
            }
            else
            {
                // In a submarine the item lands in it, in its own coordinates, so it moves with it.
                spawner.AddItemToSpawnQueue(prefab, cursor - inside.Position, inside);
            }
        }
        SetStatus(Format("spawn.done", amount, DisplayName(prefab)));
    }

    /// <summary>
    /// The server's answer to the waiting request, among the newest console lines (its ticket tells it apart from older
    /// ones); none within a few seconds means the server does not run Barohaka (it answered "command not found").
    /// </summary>
    private void CheckServerReply()
    {
        while (SpawnReplies.TryDequeue(out string? line))
        {
            if (SpawnProtocol.TryParseReply(line, out SpawnReply reply) && reply.Ticket == pendingTicket)
            {
                pendingTicket = 0;
                SetStatus(Describe(reply));
                return;
            }
        }
        if (Timing.TotalTime - pendingSince > ReplySeconds)
        {
            pendingTicket = 0;
            SetStatus(Texts.Get("spawn.server.missing"));
        }
    }

    private static string Describe(in SpawnReply reply)
    {
        string name = ItemPrefab.Prefabs.TryGet(reply.Identifier.ToIdentifier(), out ItemPrefab? prefab) && prefab is not null ? DisplayName(prefab) : reply.Identifier;
        return reply.Outcome switch
        {
            SpawnOutcome.Delivered when reply.InInventory >= reply.Amount => Format("spawn.server.inventory", reply.Amount, name),
            SpawnOutcome.Delivered => Format("spawn.server.partial", reply.Amount, name, reply.InInventory),
            SpawnOutcome.Placed => Format("spawn.done", reply.Amount, name),
            SpawnOutcome.NoCharacter => Texts.Get("spawn.noCharacter"),
            SpawnOutcome.Unknown => Format("spawn.server.unknown", reply.Identifier),
            _ => Texts.Get("spawn.server.invalid"),
        };
    }

    private void SetStatus(string text) => Window.SetStatus(text);

    private static string Format(string key, params object[] arguments) => Texts.Localizer.Format(key, arguments);

    /// <summary>
    /// Widget callbacks are called by the game's GUI, outside the module host: an exception there would reach the game, so
    /// each one runs here and is logged instead.
    /// </summary>
    private bool Guarded(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            context.ReportFailure(this, e);
        }
        return true;
    }
}
