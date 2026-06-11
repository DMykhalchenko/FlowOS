using FlowOS.Tools.GitHub.Ci;

namespace FlowOS.Tools.GitHub.Tests.Ci;

public sealed class CoverletXmlParserTests
{
    // Module A: 8 lines, 6 covered (75%); 2 branch conditions, 1 covered (50%)
    private const string XmlModuleA = """
        <?xml version="1.0" encoding="utf-8"?>
        <coverage line-rate="0.75" branch-rate="0.5"
                  lines-covered="6" lines-valid="8"
                  branches-covered="1" branches-valid="2"
                  version="1.9" timestamp="1700000000">
          <packages>
            <package name="Module.A" line-rate="0.75" branch-rate="0.5" complexity="2">
              <classes>
                <class name="Module.A.ClassA" filename="ClassA.cs" line-rate="0.75" branch-rate="0.5">
                  <lines>
                    <line number="1"  hits="3" branch="False"/>
                    <line number="2"  hits="1" branch="False"/>
                    <line number="3"  hits="0" branch="False"/>
                    <line number="4"  hits="2" branch="False"/>
                    <line number="5"  hits="1" branch="False"/>
                    <line number="6"  hits="0" branch="False"/>
                    <line number="7"  hits="4" branch="False"/>
                    <line number="8"  hits="1" branch="True" condition-coverage="50% (1/2)"/>
                  </lines>
                </class>
              </classes>
            </package>
          </packages>
        </coverage>
        """;

    // Module B: 4 lines, 4 covered (100%); no branches
    private const string XmlModuleB = """
        <?xml version="1.0" encoding="utf-8"?>
        <coverage line-rate="1.0" branch-rate="1.0"
                  lines-covered="4" lines-valid="4"
                  branches-covered="0" branches-valid="0"
                  version="1.9" timestamp="1700000000">
          <packages>
            <package name="Module.B" line-rate="1.0" branch-rate="1.0" complexity="1">
              <classes>
                <class name="Module.B.ClassB" filename="ClassB.cs" line-rate="1.0" branch-rate="1.0">
                  <lines>
                    <line number="1" hits="5" branch="False"/>
                    <line number="2" hits="2" branch="False"/>
                    <line number="3" hits="1" branch="False"/>
                    <line number="4" hits="3" branch="False"/>
                  </lines>
                </class>
              </classes>
            </package>
          </packages>
        </coverage>
        """;

    // Module A again (exercised by a second test project): 4 lines, 2 covered (50%)
    // Overlap with XmlModuleA — merged should yield A: 12 lines, 8 covered (66.7%)
    private const string XmlModuleAExtra = """
        <?xml version="1.0" encoding="utf-8"?>
        <coverage line-rate="0.5" branch-rate="0.0"
                  lines-covered="2" lines-valid="4"
                  branches-covered="0" branches-valid="0"
                  version="1.9" timestamp="1700000000">
          <packages>
            <package name="Module.A" line-rate="0.5" branch-rate="0.0" complexity="1">
              <classes>
                <class name="Module.A.ClassA2" filename="ClassA2.cs" line-rate="0.5" branch-rate="0.0">
                  <lines>
                    <line number="10" hits="1" branch="False"/>
                    <line number="11" hits="0" branch="False"/>
                    <line number="12" hits="1" branch="False"/>
                    <line number="13" hits="0" branch="False"/>
                  </lines>
                </class>
              </classes>
            </package>
          </packages>
        </coverage>
        """;

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static string WriteTemp(string xml)
    {
        var path = Path.Combine(Path.GetTempPath(), $"cobertura-test-{Guid.NewGuid():N}.xml");
        File.WriteAllText(path, xml);
        return path;
    }

    // ── MergeAll ──────────────────────────────────────────────────────────────

    [Fact]
    public void MergeAll_ReturnsNull_WhenNoFiles()
        => Assert.Null(CoverletXmlParser.MergeAll([]));

    [Fact]
    public void MergeAll_ReturnsNull_WhenAllPathsMissing()
        => Assert.Null(CoverletXmlParser.MergeAll(["nonexistent-a.xml", "nonexistent-b.xml"]));

    [Fact]
    public void MergeAll_SingleFile_MatchesTryParse()
    {
        var path = WriteTemp(XmlModuleA);
        try
        {
            var merged = CoverletXmlParser.MergeAll([path]);
            var single = CoverletXmlParser.TryParse(path);

            Assert.NotNull(merged);
            Assert.NotNull(single);
            Assert.Equal(single!.TotalLineRate,   merged!.TotalLineRate,   precision: 3);
            Assert.Equal(single!.TotalBranchRate, merged!.TotalBranchRate, precision: 3);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void MergeAll_TwoDisjointFiles_SumsLineCounts()
    {
        // A: 8 lines, 6 covered. B: 4 lines, 4 covered. Merged: 12 lines, 10 covered → 83.3%
        var pathA = WriteTemp(XmlModuleA);
        var pathB = WriteTemp(XmlModuleB);
        try
        {
            var report = CoverletXmlParser.MergeAll([pathA, pathB]);

            Assert.NotNull(report);
            Assert.Equal(10.0 / 12.0, report!.TotalLineRate, precision: 3);
            Assert.Equal(2, report.Modules.Count);
        }
        finally { File.Delete(pathA); File.Delete(pathB); }
    }

    [Fact]
    public void MergeAll_SameModuleInTwoFiles_SumsHitsForModule()
    {
        // A first: 8 lines, 6 covered. A extra: 4 lines, 2 covered.
        // Module.A merged: 12 lines, 8 covered → 66.7%
        var pathA = WriteTemp(XmlModuleA);
        var pathE = WriteTemp(XmlModuleAExtra);
        try
        {
            var report = CoverletXmlParser.MergeAll([pathA, pathE]);

            Assert.NotNull(report);
            var moduleA = Assert.Single(report!.Modules);
            Assert.Equal("Module.A", moduleA.Name);
            Assert.Equal(8.0 / 12.0, moduleA.LineRate, precision: 3);
        }
        finally { File.Delete(pathA); File.Delete(pathE); }
    }

    [Fact]
    public void MergeAll_IsStable_RegardlessOfEnumerationOrder()
    {
        var pathA = WriteTemp(XmlModuleA);
        var pathB = WriteTemp(XmlModuleB);
        try
        {
            var r1 = CoverletXmlParser.MergeAll([pathA, pathB]);
            var r2 = CoverletXmlParser.MergeAll([pathB, pathA]);

            Assert.NotNull(r1);
            Assert.NotNull(r2);
            Assert.Equal(r1!.TotalLineRate,   r2!.TotalLineRate,   precision: 6);
            Assert.Equal(r1!.TotalBranchRate, r2!.TotalBranchRate, precision: 6);
        }
        finally { File.Delete(pathA); File.Delete(pathB); }
    }

    [Fact]
    public void MergeAll_BranchCounts_SummedAcrossFiles()
    {
        // A: 2 branch conditions, 1 covered. AExtra: 0. Merged: 2 conditions, 1 covered → 50%
        var pathA = WriteTemp(XmlModuleA);
        var pathE = WriteTemp(XmlModuleAExtra);
        try
        {
            var report = CoverletXmlParser.MergeAll([pathA, pathE]);

            Assert.NotNull(report);
            Assert.Equal(1.0 / 2.0, report!.TotalBranchRate, precision: 3);
        }
        finally { File.Delete(pathA); File.Delete(pathE); }
    }

    [Fact]
    public void MergeAll_SkipsMissingPaths_AndMergesRest()
    {
        var pathA = WriteTemp(XmlModuleA);
        try
        {
            var report = CoverletXmlParser.MergeAll([pathA, "does-not-exist.xml"]);

            Assert.NotNull(report);
            Assert.Equal(6.0 / 8.0, report!.TotalLineRate, precision: 3);
        }
        finally { File.Delete(pathA); }
    }

    // ── TryParse (existing contract unchanged) ────────────────────────────────

    [Fact]
    public void TryParse_ReturnsNull_WhenFileMissing()
        => Assert.Null(CoverletXmlParser.TryParse("nonexistent.xml"));

    [Fact]
    public void TryParse_ParsesRatesFromAttributes()
    {
        var path = WriteTemp(XmlModuleA);
        try
        {
            var report = CoverletXmlParser.TryParse(path);

            Assert.NotNull(report);
            Assert.Equal(0.75, report!.TotalLineRate,   precision: 3);
            Assert.Equal(0.50, report!.TotalBranchRate, precision: 3);
            Assert.Single(report.Modules);
            Assert.Equal("Module.A", report.Modules[0].Name);
        }
        finally { File.Delete(path); }
    }
}
