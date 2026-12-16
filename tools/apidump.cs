#:property TargetFramework=net10.0
#:property Nullable=enable
// Dumps public member signatures of GodotSharp types, so code can be written against the
// real API instead of guessing names across engine versions.
//
//   dotnet run tools/apidump.cs -- <path-to-GodotSharp.dll> DisplayServer Window Image
//   dotnet run tools/apidump.cs -- <dll> DisplayServer Screen     (only members matching "Screen")
using System.Reflection;

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: dotnet run tools/apidump.cs -- <GodotSharp.dll> <Type> [name-filter] [more types...]");
    return 2;
}

var assembly = Assembly.LoadFrom(Path.GetFullPath(args[0]));
var types = assembly.GetTypes();
int exit = 0;

for (int i = 1; i < args.Length; i++)
{
    string name = args[i];
    var type = types.FirstOrDefault(t => t.Name == name);
    if (type == null)
    {
        Console.Error.WriteLine($"type not found: {name}");
        exit = 1;
        continue;
    }
    Console.WriteLine($"==== {type.FullName} {(type.IsEnum ? "(enum)" : type.IsValueType ? "(struct)" : "")}");
    if (type.IsEnum)
    {
        Console.WriteLine("    " + string.Join(", ", Enum.GetNames(type)));
        continue;
    }
    // An optional bare word right after a type name filters members by substring.
    string? filter = null;
    if (i + 1 < args.Length && !types.Any(t => t.Name == args[i + 1]) && !args[i + 1].EndsWith(".dll")) filter = args[++i];

    var members = type
        .GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
        .Where(m => filter == null || m.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
        .OrderBy(m => m.MemberType).ThenBy(m => m.Name, StringComparer.Ordinal);

    foreach (var m in members)
    {
        string signature = m switch
        {
            MethodInfo mi => $"{(mi.IsStatic ? "static " : "")}{Format(mi.ReturnType)} {mi.Name}({string.Join(", ", mi.GetParameters().Select(p => $"{Format(p.ParameterType)} {p.Name}{(p.HasDefaultValue ? " = " + (p.DefaultValue ?? "null") : "")}"))})",
            PropertyInfo p => $"{(p.GetMethod?.IsStatic == true ? "static " : "")}{Format(p.PropertyType)} {p.Name} {{ {(p.CanRead ? "get; " : "")}{(p.CanWrite ? "set; " : "")}}}",
            FieldInfo f => $"{(f.IsStatic ? "static " : "")}{Format(f.FieldType)} {f.Name}",
            EventInfo e => $"event {e.Name}",
            ConstructorInfo c => $"{type.Name}({string.Join(", ", c.GetParameters().Select(p => $"{Format(p.ParameterType)} {p.Name}"))})",
            _ => $"{m.MemberType} {m.Name}",
        };
        Console.WriteLine($"    {m.MemberType,-11} {signature}");
    }
}
return exit;

static string Format(Type t)
{
    if (t.IsGenericType) return $"{t.Name.Split('`')[0]}<{string.Join(", ", t.GetGenericArguments().Select(Format))}>";
    return t.Name;
}
