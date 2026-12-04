using System.Reflection;
using System.Reflection.Emit;
using Xunit;

namespace Graylight.ArchitectureTests;

// The direction of dependencies between Desktop's folders (its namespaces). Uses are read from the compiled IL, method
// bodies included, so it does not matter how a type came into reach: a using, a full name, or an enclosing namespace.
public sealed class DesktopFolderTests
{
    const string Root = "Graylight.Desktop";

    static readonly Dictionary<string, string[]> MayUse = new() // No folder may use the classes beside them, like Viewer.
    {
        ["Graphics"] = [],
        ["Platform"] = [],
        ["Windowing"] = ["Platform"],
        ["Loading"] = ["Graphics"],
        ["Thumbnails"] = ["Graphics"],
        ["Overlay"] = ["Graphics", "Platform", "Thumbnails"],
        ["Rendering"] = ["Graphics", "Platform", "Thumbnails", "Loading", "Overlay"],
    };

    static readonly Assembly Desktop = Assembly.Load("Graylight");

    [Fact]
    public void EveryFolderUsesOnlyTheFoldersItMay()
    {
        var breaches = new SortedSet<string>();
        foreach (Type type in Desktop.GetTypes())
        {
            if (FolderOf(type) is not { Length: > 0 } folder) continue; // not Desktop's, or beside the folders

            foreach (Type used in TypesUsedBy(type))
            {
                string? usedFolder = FolderOf(used);
                if (usedFolder is null || usedFolder == folder || MayUse[folder].Contains(usedFolder)) continue;

                breaches.Add($"{folder} uses {(usedFolder.Length > 0 ? usedFolder : "the classes beside the folders")}: "
                             + $"{Outermost(type).Name} -> {Outermost(used).Name}");
            }
        }

        Assert.Empty(breaches);
    }

    // Empty for a class beside the folders, null for a type that is not Desktop's. Compiler-generated types for
    // lambdas and iterators are nested in the class they were written in.
    static string? FolderOf(Type type)
    {
        Type outermost = Outermost(type);
        if (outermost.Assembly != Desktop || outermost.Namespace is not { } name) return null;
        if (name == Root) return "";
        return name.StartsWith(Root + ".", StringComparison.Ordinal) ? name[(Root.Length + 1)..] : null;
    }

    static Type Outermost(Type type)
    {
        while (type.DeclaringType is { } outer) type = outer;
        return type;
    }

    const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                                | BindingFlags.Static | BindingFlags.DeclaredOnly;

    static IEnumerable<Type> TypesUsedBy(Type type)
    {
        var used = new List<Type?> { type.BaseType };
        used.AddRange(type.GetInterfaces());
        used.AddRange(type.GetFields(Declared).Select(field => field.FieldType));

        foreach (MethodBase method in type.GetMethods(Declared).Concat<MethodBase>(type.GetConstructors(Declared)))
        {
            used.AddRange(method.GetParameters().Select(parameter => parameter.ParameterType));
            if (method is MethodInfo returning) used.Add(returning.ReturnType);
            if (method.GetMethodBody() is not { } body) continue;

            used.AddRange(body.LocalVariables.Select(local => local.LocalType));
            used.AddRange(TypesTouchedIn(method, body.GetILAsByteArray()!));
        }

        return used.OfType<Type>().SelectMany(WithItsParts);
    }

    // A type and the types it is made of: List<GpuImage> is made of GpuImage, and so is GpuImage[].
    static IEnumerable<Type> WithItsParts(Type type)
    {
        yield return type;
        if (type.GetElementType() is { } element)
            foreach (Type part in WithItsParts(element)) yield return part;
        foreach (Type argument in type.GenericTypeArguments)
            foreach (Type part in WithItsParts(argument)) yield return part;
    }

    static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes).GetFields()
        .Select(field => (OpCode)field.GetValue(null)!).ToDictionary(code => code.Value);

    // Walks the IL: the types whose members it calls, reads or writes, and the types it names outright.
    static IEnumerable<Type> TypesTouchedIn(MethodBase method, byte[] il)
    {
        Type[]? typeArguments = method.DeclaringType!.IsGenericType ? method.DeclaringType.GetGenericArguments() : null;
        Type[]? methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;

        for (int at = 0; at < il.Length;)
        {
            short value = il[at] == 0xFE ? (short)(0xFE00 | il[at + 1]) : il[at]; // two-byte opcodes start with 0xFE
            OpCode code = OpCodesByValue[value];
            at += code.Size;

            int operand = code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, at),
                _ => 4,
            };

            if (code.OperandType is OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineType
                or OperandType.InlineTok)
            {
                MemberInfo member = method.Module.ResolveMember(BitConverter.ToInt32(il, at), typeArguments,
                                                                methodArguments)!;
                if ((member as Type ?? member.DeclaringType) is { } touched) yield return touched;
            }

            at += operand;
        }
    }
}
