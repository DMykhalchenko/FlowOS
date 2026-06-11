using FlowOS.Tools.GitHub.Ci;
using FlowOS.Tools.GitHub.Ci.Models;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Ci;

public sealed class TrxParserTests
{
    [Theory]
    [InlineData("FlowOS.Tests.Unit.Booking.Domain.BookingTests", CiTestCategory.Unit)]
    [InlineData("FlowOS.Tests.Integration.Booking.Domain.FlowTests", CiTestCategory.Integration)]
    [InlineData("FlowOS.Tests.Component.FlowSelectCssGuardTests", CiTestCategory.Component)]
    [InlineData("FlowOS.Tests.Architecture.ModuleBoundaryTests", CiTestCategory.Architecture)]
    [InlineData("FlowOS.UI.E2E.Tests.LandingTests", CiTestCategory.E2E)]
    [InlineData("Some.Other.Namespace.Thing", CiTestCategory.Other)]
    public void Categorize_MapsNamespaceToCategory(string className, CiTestCategory expected)
        => Assert.Equal(expected, TrxParser.Categorize(className));

    [Fact]
    public void ParseXml_TalliesOutcomesByCategory()
    {
        const string trx = """
            <?xml version="1.0" encoding="UTF-8"?>
            <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <Results>
                <UnitTestResult testId="11111111-1111-1111-1111-111111111111" testName="A" outcome="Passed" />
                <UnitTestResult testId="22222222-2222-2222-2222-222222222222" testName="B" outcome="Failed" />
                <UnitTestResult testId="33333333-3333-3333-3333-333333333333" testName="C" outcome="NotExecuted" />
                <UnitTestResult testId="44444444-4444-4444-4444-444444444444" testName="D" outcome="Passed" />
              </Results>
              <TestDefinitions>
                <UnitTest id="11111111-1111-1111-1111-111111111111" name="A">
                  <TestMethod className="FlowOS.Tests.Unit.Booking.Domain.BookingTests" name="A" />
                </UnitTest>
                <UnitTest id="22222222-2222-2222-2222-222222222222" name="B">
                  <TestMethod className="FlowOS.Tests.Unit.Booking.Domain.BookingTests" name="B" />
                </UnitTest>
                <UnitTest id="33333333-3333-3333-3333-333333333333" name="C">
                  <TestMethod className="FlowOS.Tests.Unit.Booking.Domain.BookingTests" name="C" />
                </UnitTest>
                <UnitTest id="44444444-4444-4444-4444-444444444444" name="D">
                  <TestMethod className="FlowOS.Tests.Integration.Booking.Domain.FlowTests" name="D" />
                </UnitTest>
              </TestDefinitions>
            </TestRun>
            """;

        var b = TrxParser.ParseXml(trx);

        Assert.False(b.IsEmpty);
        Assert.Equal(4, b.Total);
        Assert.Equal(2, b.Passed);
        Assert.Equal(1, b.Failed);
        Assert.Equal(1, b.Skipped);

        var unit = b.Categories.Single(c => c.Category == CiTestCategory.Unit);
        Assert.Equal(1, unit.Passed);
        Assert.Equal(1, unit.Failed);
        Assert.Equal(1, unit.Skipped);

        var integration = b.Categories.Single(c => c.Category == CiTestCategory.Integration);
        Assert.Equal(1, integration.Passed);
    }

    [Fact]
    public void ParseXml_Garbage_IsEmpty()
        => Assert.True(TrxParser.ParseXml("not xml").IsEmpty);
}
