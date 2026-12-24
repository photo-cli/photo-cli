using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace PhotoCli.Tests.Utils;

/// <summary>
/// Renders the public surface of an assembly as sorted C#-like text: every public type with its public and protected members, their parameter names, default values
/// and nullable annotations. Stable across runs and platforms, so it can be compared with an approved file.
/// </summary>
public static class PublicApiText
{
	private const BindingFlags DeclaredMembers = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

	private static readonly Dictionary<Type, string> Keywords = new()
	{
		[typeof(void)] = "void", [typeof(object)] = "object", [typeof(string)] = "string", [typeof(bool)] = "bool", [typeof(byte)] = "byte", [typeof(sbyte)] = "sbyte",
		[typeof(char)] = "char", [typeof(short)] = "short", [typeof(ushort)] = "ushort", [typeof(int)] = "int", [typeof(uint)] = "uint", [typeof(long)] = "long",
		[typeof(ulong)] = "ulong", [typeof(float)] = "float", [typeof(double)] = "double", [typeof(decimal)] = "decimal",
	};

	public static string Generate(Assembly assembly, Func<Type, bool> include)
	{
		var nullability = new NullabilityInfoContext();
		var text = new StringBuilder();
		foreach (var type in assembly.GetExportedTypes().Where(include).OrderBy(t => t.FullName, StringComparer.Ordinal))
		{
			text.Append(TypeDeclaration(type)).Append('\n');
			foreach (var member in Members(type, nullability).OrderBy(m => m.Order).ThenBy(m => m.Value).ThenBy(m => m.Name, StringComparer.Ordinal).ThenBy(m => m.Text, StringComparer.Ordinal))
			{
				text.Append('\t').Append(member.Text).Append('\n');
			}
		}
		return text.ToString();
	}

	private static string TypeDeclaration(Type type)
	{
		var name = $"{type.Namespace}.{TypeName(type)}";
		if (type.IsEnum)
		{
			return $"public enum {name} : {TypeName(Enum.GetUnderlyingType(type))}";
		}
		if (type.IsInterface)
		{
			return $"public interface {name}{BaseList(type.GetInterfaces())}";
		}
		if (type.IsValueType)
		{
			return $"public struct {name}{BaseList(type.GetInterfaces())}";
		}

		var kind = type.GetMethod("<Clone>$") != null ? "record" : "class";
		var modifiers = type is { IsAbstract: true, IsSealed: true } ? "static " : type.IsAbstract ? "abstract " : type.IsSealed ? "sealed " : "";
		// Interfaces of the base type are left out: they belong to it (EF Core's DbContext implements many).
		var bases = type.GetInterfaces().Except(type.BaseType?.GetInterfaces() ?? []).ToList();
		if (type.BaseType != null && type.BaseType != typeof(object))
		{
			bases.Add(type.BaseType);
		}
		return $"public {modifiers}{kind} {name}{BaseList(bases)}";
	}

	private static string BaseList(IEnumerable<Type> types)
	{
		var names = types.Select(TypeName).ToList();
		return names.Count == 0 ? "" : " : " + string.Join(", ", names.Order(StringComparer.Ordinal));
	}

	private static IEnumerable<(int Order, long Value, string Name, string Text)> Members(Type type, NullabilityInfoContext nullability)
	{
		foreach (var constructor in type.GetConstructors(DeclaredMembers).Where(c => IsVisible(c) && !c.IsStatic))
		{
			yield return (0, 0, "", $"{Visibility(constructor)} {TypeName(type)}({Parameters(constructor, nullability)})");
		}

		foreach (var field in type.GetFields(DeclaredMembers).Where(f => IsVisible(f) && !f.IsSpecialName && !IsCompilerGenerated(f)))
		{
			if (type.IsEnum)
			{
				var value = Convert.ToInt64(field.GetRawConstantValue(), CultureInfo.InvariantCulture);
				yield return (1, value, field.Name, $"{field.Name} = {value}");
				continue;
			}
			var modifiers = field.IsLiteral ? "const " : (field.IsStatic ? "static " : "") + (field.IsInitOnly ? "readonly " : "");
			var constant = field.IsLiteral ? $" = {Literal(field.GetRawConstantValue(), field.FieldType)}" : "";
			yield return (1, 0, field.Name, $"{Visibility(field)} {modifiers}{TypeName(field.FieldType, nullability.Create(field), TupleNames(field))} {field.Name}{constant}");
		}

		foreach (var property in type.GetProperties(DeclaredMembers))
		{
			var getter = property.GetMethod is { } get && IsVisible(get) ? get : null;
			var setter = property.SetMethod is { } set && IsVisible(set) ? set : null;
			var accessor = getter ?? setter;
			if (accessor == null)
			{
				continue;
			}
			var isInit = setter != null && setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit));
			var accessors = (getter != null ? "get; " : "") + (setter != null ? isInit ? "init; " : "set; " : "");
			var required = property.IsDefined(typeof(RequiredMemberAttribute)) ? "required " : "";
			var name = property.GetIndexParameters().Length > 0 ? $"this[{string.Join(", ", property.GetIndexParameters().Select(p => Parameter(p, nullability)))}]" : property.Name;
			yield return (2, 0, property.Name, $"{Visibility(accessor)} {Modifiers(accessor)}{required}{TypeName(property.PropertyType, nullability.Create(property), TupleNames(property))} {name} {{ {accessors}}}");
		}

		foreach (var @event in type.GetEvents(DeclaredMembers).Where(e => e.AddMethod != null && IsVisible(e.AddMethod)))
		{
			yield return (3, 0, @event.Name, $"{Visibility(@event.AddMethod!)} {Modifiers(@event.AddMethod!)}event {TypeName(@event.EventHandlerType!)} {@event.Name}");
		}

		foreach (var method in type.GetMethods(DeclaredMembers).Where(m => IsVisible(m) && (!m.IsSpecialName || m.Name.StartsWith("op_")) && !m.Name.StartsWith('<')))
		{
			var genericArguments = method.IsGenericMethodDefinition ? $"<{string.Join(", ", method.GetGenericArguments().Select(a => a.Name))}>" : "";
			var returnType = TypeName(method.ReturnType, nullability.Create(method.ReturnParameter), TupleNames(method.ReturnParameter));
			yield return (4, 0, method.Name, $"{Visibility(method)} {Modifiers(method)}{returnType} {method.Name}{genericArguments}({Parameters(method, nullability)})");
		}
	}

	private static bool IsVisible(MethodBase method) => method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly;

	private static bool IsVisible(FieldInfo field) => field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly;

	private static bool IsCompilerGenerated(MemberInfo member) => member.IsDefined(typeof(CompilerGeneratedAttribute)) || member.Name.StartsWith('<');

	private static string Visibility(MethodBase method) => method.IsPublic ? "public" : "protected";

	private static string Visibility(FieldInfo field) => field.IsPublic ? "public" : "protected";

	private static string Modifiers(MethodInfo method)
	{
		if (method.IsStatic)
		{
			return "static ";
		}
		if (method.DeclaringType!.IsInterface)
		{
			return "";
		}
		if (method.GetBaseDefinition().DeclaringType != method.DeclaringType)
		{
			return method.IsFinal ? "sealed override " : "override ";
		}
		if (method.IsAbstract)
		{
			return "abstract ";
		}
		return method.IsVirtual && !method.IsFinal ? "virtual " : "";
	}

	private static string Parameters(MethodBase method, NullabilityInfoContext nullability)
	{
		var isExtension = method.IsDefined(typeof(ExtensionAttribute));
		return string.Join(", ", method.GetParameters().Select((p, index) => (isExtension && index == 0 ? "this " : "") + Parameter(p, nullability)));
	}

	private static string Parameter(ParameterInfo parameter, NullabilityInfoContext nullability)
	{
		var type = parameter.ParameterType;
		var prefix = "";
		if (type.IsByRef)
		{
			prefix = parameter.IsOut ? "out " : parameter.IsIn ? "in " : "ref ";
			type = type.GetElementType()!;
		}
		var defaultValue = parameter.HasDefaultValue ? $" = {Literal(parameter.RawDefaultValue, type)}" : "";
		return $"{prefix}{TypeName(type, nullability.Create(parameter), TupleNames(parameter))} {parameter.Name}{defaultValue}";
	}

	private static string Literal(object? value, Type type)
	{
		if (value == null || value is DBNull || value == Missing.Value)
		{
			return type.IsValueType && Nullable.GetUnderlyingType(type) == null ? "default" : "null";
		}
		var underlying = Nullable.GetUnderlyingType(type) ?? type;
		return value switch
		{
			string text => $"\"{text}\"",
			bool flag => flag ? "true" : "false",
			_ when underlying.IsEnum => $"{TypeName(underlying)}.{Enum.ToObject(underlying, value)}",
			IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
			_ => value.ToString() ?? "",
		};
	}

	/// <summary>Element names of the tuples in a signature, in the order the compiler lists them (depth first).</summary>
	private static Queue<string?>? TupleNames(ICustomAttributeProvider member) =>
		member.GetCustomAttributes(typeof(TupleElementNamesAttribute), false).OfType<TupleElementNamesAttribute>().FirstOrDefault() is { } names
			? new Queue<string?>(names.TransformNames)
			: null;

	private static string TypeName(Type type) => TypeName(type, null, null);

	private static string TypeName(Type type, NullabilityInfo? nullability, Queue<string?>? tupleNames)
	{
		if (type.IsByRef)
		{
			return TypeName(type.GetElementType()!, nullability, tupleNames);
		}
		if (Nullable.GetUnderlyingType(type) is { } underlying)
		{
			return TypeName(underlying, nullability?.GenericTypeArguments.FirstOrDefault(), tupleNames) + "?";
		}

		var nullableReference = !type.IsValueType && nullability?.ReadState == NullabilityState.Nullable ? "?" : "";
		if (type.IsArray)
		{
			return $"{TypeName(type.GetElementType()!, nullability?.ElementType, tupleNames)}[]{nullableReference}";
		}
		if (type.IsGenericParameter)
		{
			// The nullability of a type parameter depends on its constraints, which reflection doesn't report reliably: its name is enough.
			return type.Name;
		}
		if (Keywords.TryGetValue(type, out var keyword))
		{
			return keyword + nullableReference;
		}
		if (type.IsGenericType && type.GetGenericTypeDefinition().FullName!.StartsWith("System.ValueTuple`"))
		{
			var elements = type.GetGenericArguments();
			var names = elements.Select(_ => tupleNames != null && tupleNames.Count > 0 ? tupleNames.Dequeue() : null).ToList();
			var elementNullability = nullability?.GenericTypeArguments;
			return "(" + string.Join(", ", elements.Select((element, i) =>
				TypeName(element, elementNullability != null && i < elementNullability.Length ? elementNullability[i] : null, tupleNames) + (names[i] != null ? $" {names[i]}" : ""))) + ")";
		}

		var name = type.Name;
		var tick = name.IndexOf('`');
		if (tick >= 0)
		{
			name = name[..tick];
		}
		if (type.IsNested && !type.IsGenericParameter)
		{
			name = $"{TypeName(type.DeclaringType!)}.{name}";
		}
		if (type.IsGenericType)
		{
			var arguments = type.GetGenericArguments();
			var argumentNullability = nullability?.GenericTypeArguments;
			name += $"<{string.Join(", ", arguments.Select((a, i) => TypeName(a, argumentNullability != null && i < argumentNullability.Length ? argumentNullability[i] : null, tupleNames)))}>";
		}
		return name + nullableReference;
	}
}
