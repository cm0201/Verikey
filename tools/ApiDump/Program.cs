using System.Reflection;
using System.Runtime.Loader;

// AwAUI API 查询工具：列出 AwAUI 各包的公开类型，便于在离线环境下核对框架能力。
// 用法：dotnet run -- [关键字过滤]

string pkg = @"E:\_NuGetPackages";
string[] dirs =
[
    Path.Combine(pkg, "awaui.ui", "0.3.10", "lib", "net10.0"),
    Path.Combine(pkg, "awaui.foundation", "0.3.10", "lib", "net10.0"),
    Path.Combine(pkg, "awaui.platform", "0.3.10", "lib", "net10.0"),
    Path.Combine(pkg, "awaui.controls", "0.3.10", "lib", "net10.0"),
    Path.Combine(pkg, "awaui.shadcn", "0.3.10", "lib", "net10.0"),
    Path.Combine(pkg, "awaui.svg", "0.3.10", "lib", "net10.0"),
    Path.Combine(pkg, "awaui.markup", "0.3.10", "lib", "net10.0"),
];

AssemblyLoadContext.Default.Resolving += (ctx, name) =>
{
    foreach (string d in dirs)
    {
        string p = Path.Combine(d, name.Name + ".dll");
        if (File.Exists(p))
        {
            return ctx.LoadFromAssemblyPath(p);
        }
    }

    return null;
};

string[] filters = args.Where(x => !x.StartsWith("--", StringComparison.Ordinal)).ToArray();
bool Detail = args.Contains("--detail");

foreach (string dir in dirs)
{
    if (!Directory.Exists(dir))
    {
        continue;
    }

    foreach (string file in Directory.GetFiles(dir, "*.dll"))
    {
        Assembly asm;
        try
        {
            asm = Assembly.LoadFrom(file);
        }
        catch (Exception)
        {
            continue;
        }

        Type[] types;
        try
        {
            types = asm.GetExportedTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = ex.Types.Where(x => x is not null).Cast<Type>().ToArray();
        }
        catch (Exception)
        {
            continue;
        }

        foreach (Type type in types.OrderBy(x => x.FullName, StringComparer.Ordinal))
        {
            if (type.FullName is null || type.Namespace is null)
            {
                continue;
            }

            if (type.Namespace.StartsWith("System", StringComparison.Ordinal))
            {
                continue;
            }

            if (filters.Length > 0
                && !filters.Any(f => type.FullName.Contains(f, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            Console.WriteLine(type.FullName);

            if (!Detail)
            {
                continue;
            }

            foreach (PropertyInfo p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                Console.WriteLine($"    属性 {p.PropertyType.Name} {p.Name}");
            }

            foreach (MethodInfo m in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (m.IsSpecialName)
                {
                    continue;
                }

                Console.WriteLine($"    方法 {m.ReturnType.Name} {m.Name}({string.Join(", ", m.GetParameters().Select(x => x.ParameterType.Name + " " + x.Name))})");
            }
        }
    }
}
