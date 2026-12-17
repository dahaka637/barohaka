"""One-shot conversion of the 2.0.x's texts (content/lang/*.json, kept in docs/superpowers/legacy-lang) into the game's
own text packs, content/texts/<Language>.xml, beside the visor's texts that were already there (docs/adr/0021).

Only the public edition's keys come over: those a 2.0.x source file outside the special edition cites, with its
#if SPECIAL blocks taken out, plus the ones it builds from an enum's name. Each key gets the prefix "barohaka." (the game
picks at random between two packs holding the same key). A language without a key falls back to English in the game.

Usage: python3 tools/texts/convert.py <legacy repository> <legacy-lang folder> <repository>
"""
import json
import os
import re
import sys
import xml.etree.ElementTree as ET

# The game's language folders by the 2.0.x's language codes; Spanish serves both of the game's Spanish.
LANGUAGES = {
    'en': ['English'], 'de': ['German'], 'es': ['CastilianSpanish', 'LatinamericanSpanish'], 'fr': ['French'],
    'ja': ['Japanese'], 'ko': ['Korean'], 'pl': ['Polish'], 'pt-BR': ['BrazilianPortuguese'], 'ru': ['Russian'],
    'tr': ['Turkish'], 'zh-CN': ['SimplifiedChinese'], 'zh-TW': ['TraditionalChinese'],
}
# Files of the special edition (DahakaUtilities' list): what they cite is not public.
SPECIAL = ['Client/Camera/', 'Server/Camera/', 'Client/Spawn/', 'Shared/Spawn/', 'Server/Spawn/', 'Core/Spawning/',
           'Core/Loadouts/', 'Server/Intel/', 'Core/Intel/', 'Client/Interface/SettingsTab.cs',
           'Client/Interface/DiagnosticsModule.cs', 'Shared/Diagnostics/TestHarness.cs', 'Shared/Edition.cs']
# Keys built from a name: the settings' targets and corners, mission kinds, the public keys' labels (the sight modes, the
# cycle and spawn keys are the special edition's).
BUILT = ['settings.aim.targets.', 'settings.corner.', 'intel.kind.', 'settings.key.menu', 'settings.key.lock', 'settings.key.map',
         'settings.key.range', 'settings.key.sight']


def public_source(text):
    """The source with its #if SPECIAL blocks taken out (an #else's part kept)."""
    out, skipping, depth = [], False, 0
    for line in text.split('\n'):
        stripped = line.strip()
        if stripped.startswith('#if SPECIAL'):
            skipping, depth = True, 1
            continue
        if skipping:
            if stripped.startswith('#if'):
                depth += 1
            elif stripped.startswith('#endif'):
                depth -= 1
                if depth == 0:
                    skipping = False
            elif stripped.startswith('#else') and depth == 1:
                skipping = False
            continue
        out.append(line)
    return '\n'.join(out)


def cited_keys(legacy, keys):
    cited = set()
    src = os.path.join(legacy, 'src')
    for folder, _, files in os.walk(src):
        for name in files:
            path = os.path.join(folder, name).replace('\\', '/')
            if not name.endswith('.cs') or any(part in path for part in SPECIAL):
                continue
            text = public_source(open(path, encoding='utf-8').read())
            cited.update(re.findall(r'"([A-Za-z0-9_.]+)"', text))
    public = {k for k in keys if k in cited or any(k.startswith(p) for p in BUILT)}
    # A public option's tooltip is its key and ".tooltip".
    return public | {k for k in keys if k.endswith('.tooltip') and k[:-len('.tooltip')] in public}


def main(legacy, lang, repo):
    english = json.load(open(os.path.join(lang, 'en.json'), encoding='utf-8'))
    public = cited_keys(legacy, english)
    texts = os.path.join(repo, 'content', 'texts')
    for code, languages in LANGUAGES.items():
        values = json.load(open(os.path.join(lang, code + '.json'), encoding='utf-8'))
        for language in languages:
            path = os.path.join(texts, language + '.xml')
            tree = ET.parse(path)
            root = tree.getroot()
            for key in sorted(public, key=list(english).index):
                if key in values:
                    ET.SubElement(root, 'barohaka.' + key).text = values[key]
            ET.indent(tree, space='  ')
            tree.write(path, encoding='utf-8', xml_declaration=True)
    print(f'{len(public)} of {len(english)} keys are public; written into {len(os.listdir(texts))} text packs in {texts}')


if __name__ == '__main__':
    main(*sys.argv[1:4])
