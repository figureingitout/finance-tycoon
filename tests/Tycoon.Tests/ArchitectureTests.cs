using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Reads the compiled simulation and fails if it uses anything that could differ between devices.</summary>
public class ArchitectureTests
{
    private static readonly string[] Simulation = { "Sim.Core", "Sim.Ledger", "Sim.Macro", "Sim.Markets", "Sim.Tax", "Sim.Life", "Sim.Credit", "Sim.Assets", "Sim.Contracts", "Sim.Coins", "Sim.Companies", "Sim.Goods", "Sim.Property", "Sim.Firms", "Sim.Banks", "Sim.Actors", "Sim.World" };

    private static readonly string[] Forbidden =
    {
        "System.Single", "System.Double", "System.DateTime", "System.DateTimeOffset", "System.TimeZoneInfo", "System.Diagnostics.Stopwatch",
        "System.Random", "System.Guid", "System.Environment", "System.Math::Sqrt", "System.Math::Pow", "System.IO.", "System.Threading.",
        "System.Collections.Generic.Dictionary", "System.Collections.Generic.HashSet", "System.Collections.Hashtable",
        "System.HashCode", "System.Linq.", "UnityEngine", "System.Object::GetHashCode", "System.String::GetHashCode",
    };

    private static ModuleDefinition Open(string name) => ModuleDefinition.ReadModule(Path.Combine(AppContext.BaseDirectory, "Tycoon." + name + ".dll"));

    public static TheoryData<string> SimulationNames() => new(Simulation);

    [Theory]
    [MemberData(nameof(SimulationNames))]
    public void The_simulation_uses_nothing_that_varies_between_devices(string name)
    {
        using ModuleDefinition module = Open(name);
        var found = new SortedSet<string>();
        foreach (TypeDefinition type in module.GetTypes())
        {
            foreach (FieldDefinition field in type.Fields) Check(field.FieldType.FullName, field.FullName);
            foreach (MethodDefinition method in type.Methods)
            {
                Check(method.FullName, method.FullName);
                if (!method.HasBody) continue;
                foreach (VariableDefinition local in method.Body.Variables) Check(local.VariableType.FullName, method.FullName);
                foreach (Instruction step in method.Body.Instructions)
                {
                    if (step.OpCode.Code is Code.Ldc_R4 or Code.Ldc_R8 or Code.Conv_R4 or Code.Conv_R8 or Code.Conv_R_Un)
                        found.Add(method.FullName + " uses floating point");
                    if (step.Operand is MemberReference member) Check(member.FullName, method.FullName);
                }
            }
        }
        Assert.Empty(found);

        void Check(string used, string where)
        {
            foreach (string item in Forbidden)
            {
                if (used.Contains(item, StringComparison.Ordinal)) found.Add(where + " uses " + item);
            }
        }
    }

    [Fact]
    public void The_simulation_depends_only_on_itself()
    {
        foreach (string name in Simulation)
        {
            using ModuleDefinition module = Open(name);
            Assert.All(module.AssemblyReferences, r => Assert.True(r.Name == "netstandard" || r.Name.StartsWith("Tycoon.Sim.", StringComparison.Ordinal), name + " uses " + r.Name));
        }
    }

    [Fact]
    public void Only_the_admin_assembly_reaches_admin_tools()
    {
        foreach (string name in new[] { "Service", "Screens", "Charts", "Content" })
        {
            using ModuleDefinition module = Open(name);
            Assert.DoesNotContain(module.AssemblyReferences, r => r.Name == "Tycoon.AdminTools");
        }
    }

    /// <summary>Unity builds the same code from its own project files, so both sets must agree.</summary>
    [Fact]
    public void Unity_project_files_match_the_dotnet_ones()
    {
        string[] projects = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "projects"), "*.csproj", SearchOption.AllDirectories);
        Assert.Equal(22, projects.Length);
        foreach (string project in projects)
        {
            string name = Path.GetFileNameWithoutExtension(project), folder = Path.GetDirectoryName(project)!;
            XDocument source = XDocument.Load(project);
            JObject unity = JObject.Parse(File.ReadAllText(Path.Combine(folder, "Tycoon." + name + ".asmdef")));
            Assert.Equal("Tycoon." + name, (string?)unity["name"]);
            Assert.True((bool)unity["noEngineReferences"]!);
            Assert.Equal(
                source.Descendants("ProjectReference").Select(r => "Tycoon." + Path.GetFileNameWithoutExtension(r.Attribute("Include")!.Value)).Order(),
                unity["references"]!.Select(r => (string)r!).Order());
            Assert.Equal("-checked+\n-nullable:enable\n", File.ReadAllText(Path.Combine(folder, "csc.rsp")).ReplaceLineEndings("\n"));
        }
    }

    /// <summary>
    /// A number with a fraction may be cut to a byte on a computer when it is just above 255, but an iPhone calls that an
    /// overflow and draws nothing at all. That is how the buildings vanished from the turning map. Only the palette, which
    /// rounds and limits first, turns numbers into bytes.
    /// </summary>
    [Fact]
    public void Only_the_palette_turns_numbers_into_parts_of_a_color()
    {
        string[] files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "app-code"), "*.cs");
        Assert.True(files.Length > 10);
        foreach (string file in files.Where(file => Path.GetFileName(file) != "Palette.cs"))
        {
            string code = File.ReadAllText(file);
            Assert.All(new[] { "(byte)", "(sbyte)", "(short)" }, cast => Assert.False(code.Contains(cast, StringComparison.Ordinal), Path.GetFileName(file) + " has " + cast + ", use Palette.Level"));
        }
    }
}
