// TextTableRulesTests.cs - checks that every text key the code uses is in the mod's text table.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using KyBoatStoolChests.Tests.Common;
using KyBoatStoolChests.Ui;

namespace KyBoatStoolChests.Tests.Integration;

/// <summary>A key without a text would show as the key itself (user 2026-12-24: all texts translatable).</summary>
[TestFixture]
public class TextTableRulesTests
{
    private static readonly Regex Key = new("\"(kyboatstoolchests_[a-z_]+)\"");

    [Test]
    public void EveryTextKeyInTheCode_IsInTheTable()
    {
        List<string> used = Directory.GetFiles(TestPaths.Src, "*.cs", SearchOption.AllDirectories)
            .SelectMany(file => Key.Matches(File.ReadAllText(file)).Cast<Match>())
            .Select(match => match.Groups[1].Value).Distinct().ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(used, Is.Not.Empty);
            Assert.That(used.Where(key => !UiText.En.ContainsKey(key)), Is.Empty);
        }
    }
}
