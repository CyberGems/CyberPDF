using CyberPDF.Core.Documents;
using CyberPDF.Core.Text;
using Xunit;

namespace CyberPDF.Tests;

/// <summary>
/// The spatial grid must be invisible: every query answers exactly what the
/// original linear scans answered, ties included. These tests compare the
/// public surface against brute-force reference implementations of the old
/// algorithms over randomized and adversarial layers.
/// </summary>
public sealed class PageTextLayerGridTests
{
    private static readonly PageSize SmallPage = new(200, 100);

    // --- Reference implementations (the documented query semantics) ---------
    // Both skip characters with no geometry: failed box extraction returns
    // (0,0,0,0), which under clamped-area scoring would win every query near
    // the page origin.

    private static TextCharacter? ReferenceHitTest(IReadOnlyList<TextCharacter> characters, double x, double y, double tolerance)
    {
        TextCharacter? exact = null;
        var exactArea = double.MaxValue;
        TextCharacter? near = null;
        var nearArea = double.MaxValue;

        foreach (var candidate in characters)
        {
            if (candidate.Width <= 0 && candidate.Height <= 0)
            {
                continue;
            }
            var inside = x >= candidate.Left && x <= candidate.Right
                && y >= candidate.Bottom && y <= candidate.Top;
            var close = x >= candidate.Left - tolerance && x <= candidate.Right + tolerance
                && y >= candidate.Bottom - tolerance && y <= candidate.Top + tolerance;
            if (!close)
            {
                continue;
            }

            var area = Math.Max(candidate.Width, 0.01) * Math.Max(candidate.Height, 0.01);
            if (inside)
            {
                if (area < exactArea)
                {
                    exactArea = area;
                    exact = candidate;
                }
            }
            else if (area < nearArea)
            {
                nearArea = area;
                near = candidate;
            }
        }

        return exact ?? near;
    }

    private static List<int> ReferenceCharactersIn(IReadOnlyList<TextCharacter> characters, double left, double bottom, double right, double top)
    {
        var result = new List<int>();
        foreach (var c in characters)
        {
            if (c.Width <= 0 && c.Height <= 0)
            {
                continue;
            }
            if (c.Right < left || c.Left > right || c.Top < bottom || c.Bottom > top)
            {
                continue;
            }
            result.Add(c.Index);
        }
        return result;
    }

    private static int ReferenceClosestCharacterIndex(IReadOnlyList<TextCharacter> characters, double x, double y, double maxDistance)
    {
        if (characters.Count == 0)
        {
            return -1;
        }

        var maxSq = double.IsFinite(maxDistance) ? maxDistance * maxDistance : double.PositiveInfinity;
        var bestOnLine = -1;
        var bestOnLineDx = double.MaxValue;
        var bestOnLineArea = double.MaxValue;
        var bestFallback = -1;
        var bestFallbackScore = double.MaxValue;

        foreach (var character in characters)
        {
            if (character.Width <= 0 && character.Height <= 0)
            {
                continue;
            }

            var dx = Math.Max(0, Math.Max(character.Left - x, x - character.Right));
            var dy = Math.Max(0, Math.Max(character.Bottom - y, y - character.Top));
            var rawDistSq = dx * dx + dy * dy;
            if (rawDistSq > maxSq)
            {
                continue;
            }

            if (dy == 0)
            {
                var area = Math.Max(character.Width, 0.01) * Math.Max(character.Height, 0.01);
                if (dx < bestOnLineDx || (dx == bestOnLineDx && area < bestOnLineArea))
                {
                    bestOnLineDx = dx;
                    bestOnLineArea = area;
                    bestOnLine = character.Index;
                }
                continue;
            }

            var weighted = dx * dx + (dy * 8.0) * (dy * 8.0);
            if (weighted < bestFallbackScore)
            {
                bestFallbackScore = weighted;
                bestFallback = character.Index;
            }
        }

        return bestOnLine >= 0 ? bestOnLine : bestFallback;
    }

    // --- Layer factories ----------------------------------------------------

    /// <summary>Text-like layer: rows of small glyphs with realistic spacing.</summary>
    private static PageTextLayer TextLayer(int rows, int charsPerRow)
    {
        var characters = new List<TextCharacter>();
        var index = 0;
        for (var row = 0; row < rows; row++)
        {
            var top = 90 - row * 14;
            for (var col = 0; col < charsPerRow; col++)
            {
                var left = 10 + col * 8;
                characters.Add(new TextCharacter(index++, 'a' + (index % 26), left, left + 6, top - 10, top));
            }
        }
        return PageTextLayer.Create(characters.ToArray(), SmallPage);
    }

    /// <summary>Adversarial layer: overlaps, degenerate boxes, negative coords, huge glyphs, ties.</summary>
    private static PageTextLayer AdversarialLayer()
    {
        var characters = new List<TextCharacter>
        {
            new(0, 'x', 0, 0, 0, 0),                       // failed extraction: zero box
            new(1, 'y', 0, 0, 0, 0),                       // second zero box at the origin
            new(2, 'A', 10, 20, 80, 92),                   // baseline glyph
            new(3, 'B', 12, 18, 82, 90),                   // smaller glyph inside A's box (area tie path)
            new(4, 'C', 18, 22, 78, 95),                   // overlapping, taller
            new(5, 'D', -30, -20, -10, 5),                 // negative coordinates
            new(6, 'E', 500, 900, 500, 900),               // far outside the small page
            new(7, 'F', 0, 4000, 0, 4000),                 // giant glyph: overflow path
            new(8, 'G', 100, 106, 50, 56),                 // exact tie partner for H
            new(9, 'H', 100, 106, 50, 56),                 // same box as G: area tie, first wins
            new(10, 'I', 33, 33, 44, 44),                  // zero-size box (Width == Height == 0)
            new(11, 'J', -5, 5, 85, 95),                   // straddles x = 0
        };
        return PageTextLayer.Create(characters.ToArray(), SmallPage);
    }

    private static IEnumerable<(double X, double Y)> QueryPoints(Random random)
    {
        yield return (0, 0);
        yield return (-100, -100);
        yield return (1000, 1000);
        yield return (15, 86);
        yield return (100.5, 53.25);
        for (var i = 0; i < 300; i++)
        {
            yield return (random.Next(-60, 1100) + random.NextDouble(), random.Next(-60, 1100) + random.NextDouble());
        }
    }

    private static IEnumerable<(double L, double B, double R, double T)> QueryRects(Random random)
    {
        yield return (0, 0, 200, 100);
        yield return (-1000, -1000, 5000, 5000);
        yield return (12, 82, 18, 90);
        for (var i = 0; i < 200; i++)
        {
            var left = random.Next(-50, 250);
            var bottom = random.Next(-50, 150);
            yield return (left, bottom, left + random.Next(0, 60), bottom + random.Next(0, 40));
        }
    }

    // --- Equivalence tests --------------------------------------------------

    [Fact]
    public void HitTestMatchesTheLinearReferenceOnTextLayers()
    {
        var random = new Random(20261209);
        var layer = TextLayer(6, 20);
        var characters = layer.Characters;

        foreach (var (x, y) in QueryPoints(random))
        {
            var expected = ReferenceHitTest(characters, x, y, 3);
            var actual = layer.HitTest(x, y);
            Assert.Equal(expected?.Index, actual?.Index);
        }
    }

    [Fact]
    public void HitTestMatchesTheLinearReferenceOnAdversarialLayers()
    {
        var random = new Random(112358);
        var layer = AdversarialLayer();
        var characters = layer.Characters;

        foreach (var (x, y) in QueryPoints(random))
        {
            var expected = ReferenceHitTest(characters, x, y, 3);
            var actual = layer.HitTest(x, y);
            Assert.Equal(expected?.Index, actual?.Index);
        }
    }

    [Fact]
    public void HitTestFallsBackToTheLinearPathForLargerTolerances()
    {
        var layer = AdversarialLayer();
        var characters = layer.Characters;

        foreach (var tolerance in new[] { 0.0, 1.5, 3.0, 7.25, 40.0 })
        {
            var random = new Random((int)tolerance * 7919);
            foreach (var (x, y) in QueryPoints(random))
            {
                var expected = ReferenceHitTest(characters, x, y, tolerance);
                var actual = layer.HitTest(x, y, tolerance);
                Assert.Equal(expected?.Index, actual?.Index);
            }
        }
    }

    [Fact]
    public void CharactersInMatchesTheLinearReference()
    {
        var random = new Random(271828);
        foreach (var layer in new[] { TextLayer(5, 15), AdversarialLayer() })
        {
            var characters = layer.Characters;
            foreach (var (left, bottom, right, top) in QueryRects(random))
            {
                var expected = ReferenceCharactersIn(characters, left, bottom, right, top);
                var actual = layer.CharactersIn(left, bottom, right, top);
                Assert.Equal(expected, actual);
            }
        }
    }

    [Fact]
    public void ClosestCharacterIndexMatchesTheLinearReferenceWithFiniteRadius()
    {
        var random = new Random(161803);
        foreach (var layer in new[] { TextLayer(5, 15), AdversarialLayer() })
        {
            var characters = layer.Characters;
            foreach (var (x, y) in QueryPoints(random))
            {
                foreach (var maxDistance in new[] { 0.0, 6.0, 24.0, 1000.0 })
                {
                    var expected = ReferenceClosestCharacterIndex(characters, x, y, maxDistance);
                    var actual = TextSelectionEngine.ClosestCharacterIndex(layer, x, y, maxDistance);
                    Assert.Equal(expected, actual);
                }
            }
        }
    }

    [Fact]
    public void ClosestCharacterIndexMatchesTheLinearReferenceUnbounded()
    {
        var random = new Random(314159);
        foreach (var layer in new[] { TextLayer(5, 15), AdversarialLayer() })
        {
            var characters = layer.Characters;
            foreach (var (x, y) in QueryPoints(random))
            {
                var expected = ReferenceClosestCharacterIndex(characters, x, y, double.PositiveInfinity);
                var actual = TextSelectionEngine.ClosestCharacterIndex(layer, x, y);
                Assert.Equal(expected, actual);
            }
        }
    }

    [Fact]
    public void ClosestCharacterIndexStaysExactWhenTheGridIsUnavailable()
    {
        // A NaN box forces the linear path; the answer must not change.
        var characters = new[]
        {
            new TextCharacter(0, 'a', 10, 20, 80, 92),
            new TextCharacter(1, 'b', double.NaN, 30, 70, 90),
            new TextCharacter(2, 'c', 40, 50, 60, 70),
        };
        var layer = PageTextLayer.Create(characters, SmallPage);

        var random = new Random(65536);
        foreach (var (x, y) in QueryPoints(random))
        {
            Assert.Equal(
                ReferenceClosestCharacterIndex(characters, x, y, double.PositiveInfinity),
                TextSelectionEngine.ClosestCharacterIndex(layer, x, y));
            Assert.Equal(
                ReferenceHitTest(characters, x, y, 3)?.Index,
                layer.HitTest(x, y)?.Index);
        }
    }

    [Fact]
    public void EmptyLayerQueriesStayEmpty()
    {
        var empty = PageTextLayer.Empty(SmallPage);
        Assert.Null(empty.HitTest(10, 10));
        Assert.Empty(empty.CharactersIn(-100, -100, 1000, 1000));
        Assert.Equal(-1, TextSelectionEngine.ClosestCharacterIndex(empty, 10, 10));
        Assert.Equal(-1, TextSelectionEngine.ClosestCharacterIndex(empty, 10, 10, 24));
    }

    [Fact]
    public void ZeroBoxCharactersNeverWinQueries()
    {
        // A layer whose only glyphs near the origin are failed-extraction
        // boxes: their clamped area used to win every hit test and every
        // selection rectangle touching the origin.
        var layer = PageTextLayer.Create(
            new[]
            {
                new TextCharacter(0, 'x', 0, 0, 0, 0),
                new TextCharacter(1, 'y', 0, 0, 0, 0),
                new TextCharacter(2, 'A', 100, 110, 80, 92),
            },
            SmallPage);

        Assert.Null(layer.HitTest(1, 1));
        Assert.Empty(layer.CharactersIn(-1, -1, 1, 1));

        // The same contract holds when a NaN box forces the linear path.
        var linear = PageTextLayer.Create(
            new[]
            {
                new TextCharacter(0, 'x', 0, 0, 0, 0),
                new TextCharacter(1, 'y', double.NaN, 10, 10, 20),
            },
            SmallPage);
        Assert.Null(linear.HitTest(1, 1));
        Assert.DoesNotContain(0, linear.CharactersIn(-1, -1, 1, 1));
    }

    [Fact]
    public void GridAnswersLargeTextPagesWithoutScanningEveryGlyph()
    {
        // A dense page must still produce exact answers; the point is that the
        // queries below run against the grid, not a full scan. Correctness is
        // what the reference comparison proves elsewhere, so here we assert the
        // structural expectations a reader UI depends on.
        var layer = TextLayer(40, 60);
        Assert.False(layer.IsEmpty);
        Assert.Equal(2400, layer.Characters.Count);

        // First glyph of the first row: x 10..16, y 80..90.
        var hit = layer.HitTest(12, 85);
        Assert.NotNull(hit);
        Assert.Equal(0, hit!.Value.Index);

        // Drag along the first row past its end: stays on that line.
        var endOfLine = TextSelectionEngine.ClosestCharacterIndex(layer, 490, 85);
        Assert.InRange(endOfLine, 0, 59);

        // A selection box over the whole first row returns exactly its glyphs.
        var inRow = layer.CharactersIn(0, 79, 612, 91);
        Assert.Equal(60, inRow.Count);
        Assert.Equal(Enumerable.Range(0, 60), inRow);
    }
}