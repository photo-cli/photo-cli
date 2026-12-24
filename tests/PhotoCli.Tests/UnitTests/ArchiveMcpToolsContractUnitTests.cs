using System.Reflection;
using System.Text;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PhotoCli.Archive.McpTools;

namespace PhotoCli.Tests.UnitTests;

/// <summary>
/// The tool names, their parameters and the dependencies of the tool classes are a contract: MCP clients send these names, and host applications apply access rules
/// by tool name, meter the image tools by their view_ prefix and narrow every query by replacing <see cref="IDbService"/>.
/// </summary>
public class ArchiveMcpToolsContractUnitTests
{
	private static readonly Type[] ToolTypes = [typeof(ArchiveQueryMcpTools), typeof(ArchiveLocalMcpTools)];

	[Fact]
	public void QueryToolsConstructor_ShouldOnlyDependOnIDbServiceAndIPhotoImageService()
	{
		var constructor = typeof(ArchiveQueryMcpTools).GetConstructors().Should().ContainSingle().Subject;

		// A host that replaces IDbService must see every query of the remote-reachable tools.
		constructor.GetParameters().Select(p => p.ParameterType).Should().Equal(typeof(IDbService), typeof(IPhotoImageService));
	}

	[Fact]
	public void QueryTools_ShouldPrefixExactlyTheImageReturningToolsWithView()
	{
		foreach (var (name, method) in ToolMethods(typeof(ArchiveQueryMcpTools)))
		{
			var returnsImages = method.ReturnType == typeof(Task<CallToolResult>);
			name.StartsWith("view_").Should().Be(returnsImages, $"{name} {(returnsImages ? "returns" : "doesn't return")} images");
		}
	}

	[Fact]
	public void QueryTools_ShouldHaveNoToolThatOpensPhotosOnTheHost()
	{
		ToolMethods(typeof(ArchiveQueryMcpTools)).Select(t => t.Name).Should().NotContain(name => name.StartsWith("open_"));
		ToolMethods(typeof(ArchiveLocalMcpTools)).Select(t => t.Name).Should().OnlyContain(name => name.StartsWith("open_"));
	}

	[Fact]
	public void ToolSchemas_ShouldMatchTheApprovedFile()
	{
		var text = new StringBuilder();
		foreach (var type in ToolTypes)
		{
			text.Append(type.Name).Append('\n');
			foreach (var (_, method) in ToolMethods(type).OrderBy(t => t.Name, StringComparer.Ordinal))
			{
				var tool = McpServerTool.Create(method, _ => throw new NotSupportedException("The schema test never calls a tool"));
				text.Append('\t').Append(tool.ProtocolTool.Name).Append('(').Append(InputParameters(tool.ProtocolTool.InputSchema)).Append(")\n");
			}
		}

		ApprovedFile.Verify("McpTools.InputSchema.approved.txt", text.ToString());
	}

	private static IEnumerable<(string Name, MethodInfo Method)> ToolMethods(Type type) =>
		type.GetMethods()
			.Select(method => (Attribute: method.GetCustomAttribute<McpServerToolAttribute>(), Method: method))
			.Where(t => t.Attribute != null)
			.Select(t => (t.Attribute!.Name!, t.Method));

	private static string InputParameters(JsonElement inputSchema)
	{
		var required = inputSchema.TryGetProperty("required", out var requiredNames) ? requiredNames.EnumerateArray().Select(n => n.GetString()).ToHashSet() : [];
		if (!inputSchema.TryGetProperty("properties", out var properties))
		{
			return "";
		}
		return string.Join(", ", properties.EnumerateObject().Select(property =>
		{
			var type = property.Value.TryGetProperty("type", out var typeElement) ? typeElement.GetRawText() : "?";
			var defaultValue = property.Value.TryGetProperty("default", out var defaultElement) ? $" = {defaultElement.GetRawText()}" : "";
			return $"{property.Name}: {type}{defaultValue}{(required.Contains(property.Name) ? " required" : "")}";
		}));
	}
}
