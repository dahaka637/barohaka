using System.Reflection;
using System.Reflection.Emit;

namespace Barohaka.Platform.Bindings;

/// <summary>
/// Compiled accessors for members of non-public game types, taking the instance as <see cref="object"/>. One dynamic
/// method each, built at bind time: reading through them costs a call, never a boxing allocation or a reflection lookup.
/// </summary>
internal static class Accessors
{
    /// <summary>A getter for instance field <paramref name="field"/> of type <typeparamref name="T"/>.</summary>
    public static Func<object, T> Field<T>(FieldInfo field)
    {
        if (field.IsStatic || !typeof(T).IsAssignableFrom(field.FieldType))
        {
            throw new MissingFieldException($"{field.DeclaringType?.Name}.{field.Name} is not an instance field of type {typeof(T).Name}");
        }
        var method = new DynamicMethod($"get_{field.Name}", typeof(T), [typeof(object)], field.DeclaringType!.Module, skipVisibility: true);
        ILGenerator il = method.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Castclass, field.DeclaringType);
        il.Emit(OpCodes.Ldfld, field);
        il.Emit(OpCodes.Ret);
        return method.CreateDelegate<Func<object, T>>();
    }

    /// <summary>A getter for instance field <paramref name="field"/> of an int-backed enum type, as its number (no boxing).</summary>
    public static Func<object, int> EnumField(FieldInfo field)
    {
        if (field.IsStatic || !field.FieldType.IsEnum || Enum.GetUnderlyingType(field.FieldType) != typeof(int))
        {
            throw new MissingFieldException($"{field.DeclaringType?.Name}.{field.Name} is not an instance field of an int enum");
        }
        var method = new DynamicMethod($"get_{field.Name}", typeof(int), [typeof(object)], field.DeclaringType!.Module, skipVisibility: true);
        ILGenerator il = method.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Castclass, field.DeclaringType);
        il.Emit(OpCodes.Ldfld, field);
        il.Emit(OpCodes.Ret);
        return method.CreateDelegate<Func<object, int>>();
    }

    /// <summary>A setter for instance field <paramref name="field"/> of type <typeparamref name="T"/>.</summary>
    public static Action<object, T> SetField<T>(FieldInfo field)
    {
        if (field.IsStatic || field.FieldType != typeof(T))
        {
            throw new MissingFieldException($"{field.DeclaringType?.Name}.{field.Name} is not an instance field of type {typeof(T).Name}");
        }
        var method = new DynamicMethod($"set_{field.Name}", typeof(void), [typeof(object), typeof(T)], field.DeclaringType!.Module, skipVisibility: true);
        ILGenerator il = method.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Castclass, field.DeclaringType);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Stfld, field);
        il.Emit(OpCodes.Ret);
        return method.CreateDelegate<Action<object, T>>();
    }

    /// <summary>A call to parameterless instance method (or property getter) <paramref name="getter"/>.</summary>
    public static Func<object, T> Call<T>(MethodInfo getter)
    {
        if (getter.IsStatic || getter.GetParameters().Length != 0 || !typeof(T).IsAssignableFrom(getter.ReturnType))
        {
            throw new MissingMethodException($"{getter.DeclaringType?.Name}.{getter.Name} is not a parameterless instance method returning {typeof(T).Name}");
        }
        var method = new DynamicMethod($"call_{getter.Name}", typeof(T), [typeof(object)], getter.DeclaringType!.Module, skipVisibility: true);
        ILGenerator il = method.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Castclass, getter.DeclaringType);
        il.Emit(getter.IsVirtual ? OpCodes.Callvirt : OpCodes.Call, getter);
        il.Emit(OpCodes.Ret);
        return method.CreateDelegate<Func<object, T>>();
    }
}
