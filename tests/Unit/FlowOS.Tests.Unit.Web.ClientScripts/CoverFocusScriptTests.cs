// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// <summary>D52-G1, DEC-424 — `cover-focus.js` turns `data-cover-focus="x,y"` into an `object-position`. Jint runs the SHIPPED file, not a copy.</summary>
public sealed class CoverFocusScriptTests
{
    private readonly Engine _js = Load();

    private string? Position(string? value)
    {
        _js.SetValue("input", value);
        var result = _js.Evaluate("flowosCoverFocus.position(input)");
        return result.IsNull() || result.IsUndefined() ? null : result.AsString();
    }

    [Theory]
    [InlineData("0.5,0.5", "50% 50%")]
    [InlineData("0.25,0.8", "25% 80%")]
    [InlineData("0,1", "0% 100%")]
    [InlineData("0.123456,0.5", "12.35% 50%")]
    public void APoint_BecomesAnObjectPosition(string value, string expected)
        => Assert.Equal(expected, Position(value));

    [Theory]
    [InlineData("-0.3,2", "0% 100%")]
    public void APointOutsideTheSquare_IsClamped(string value, string expected)
        => Assert.Equal(expected, Position(value));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0.5")]
    [InlineData("0.5,0.5,0.5")]
    [InlineData("a,b")]
    [InlineData("NaN,0.5")]
    [InlineData("0.5,Infinity")]
    public void WhatIsNotAPoint_LeavesThePhotoCentred(string? value)
        => Assert.Null(Position(value));

    private static Engine Load()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/cover-focus.js";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
            {
                var engine = new Engine();
                engine.Execute(File.ReadAllText(candidate));
                return engine;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException($"{relative} was not found above {AppContext.BaseDirectory}.");
    }
}
