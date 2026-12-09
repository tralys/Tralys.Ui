using System.Globalization;
using Tralys.Ui.Components;

namespace Tralys.Ui.Tests;

public sealed class NumberTextTests
{
    [Test]
    public async Task A_double_or_a_long_writes_the_text_its_N_format_gives_to_any_places_in_any_culture()
    {
        NumberFormatInfo[] infos =
        [
            NumberFormatInfo.InvariantInfo,
            CultureInfo.GetCultureInfo("de-DE").NumberFormat,
            Culture(pattern: 0, sizes: [3, 2], group: " ", point: ",", minus: "-"),
            Culture(pattern: 2, sizes: [1, 2, 0], group: "..", point: "<>", minus: "~-"),
            Culture(pattern: 3, sizes: [3], group: "'", point: "dec", minus: "minus"),
            Culture(pattern: 4, sizes: [], group: ".", point: ",", minus: "−"),
        ];
        var random = new Random(20261209);
        var formats = new string[100];
        for (var places = 0; places < formats.Length; places++)
            formats[places] = "N" + places;
        var mismatches = new List<string>();
        char[]? buffer = null;
        var turn = 0;

        foreach (var value in Doubles(random))
        {
            for (var places = 0; places < formats.Length; places++)
            {
                var info = infos[turn++ % infos.Length];
                var length = NumberText.Write(ref buffer, value, places, info);
                Check(value.ToString(formats[places], info), buffer.AsSpan(0, length), value);
            }
        }
        foreach (var value in Longs(random))
        {
            for (var places = 0; places < formats.Length; places++)
            {
                var info = infos[turn++ % infos.Length];
                var length = NumberText.Write(ref buffer, value, places, info);
                Check(value.ToString(formats[places], info), buffer.AsSpan(0, length), value);
            }
        }

        await Assert.That(mismatches).IsEmpty();

        void Check(string expected, ReadOnlySpan<char> written, object value)
        {
            if (mismatches.Count < 20 && !written.SequenceEqual(expected))
                mismatches.Add(
                    FormattableString.Invariant(
                        $"{value} in culture {(turn - 1) % infos.Length}: {expected} but wrote {written.ToString()}"
                    )
                );
        }
    }

    static NumberFormatInfo Culture(
        int pattern,
        int[] sizes,
        string group,
        string point,
        string minus
    )
    {
        var info = (NumberFormatInfo)NumberFormatInfo.InvariantInfo.Clone();
        info.NumberNegativePattern = pattern;
        info.NumberGroupSizes = sizes;
        info.NumberGroupSeparator = group;
        info.NumberDecimalSeparator = point;
        info.NegativeSign = minus;
        info.NaNSymbol = "not a number";
        info.PositiveInfinitySymbol = "endless";
        info.NegativeInfinitySymbol = "minus endless";
        return info;
    }

    static List<double> Doubles(Random random)
    {
        List<double> values =
        [
            0.0,
            -0.0,
            double.NaN,
            double.PositiveInfinity,
            double.NegativeInfinity,
            double.Epsilon,
            -double.Epsilon,
            double.MaxValue,
            double.MinValue,
            2.2250738585072014E-308,
            0.5,
            1.5,
            2.5,
            -2.5,
            2.675,
            1234.5,
            -1235.5,
            (1L << 51) + 0.5,
            (1L << 51) + 1.5,
        ];
        for (var exponent = -320; exponent <= 308; exponent++)
        {
            var power = double.Parse($"1e{exponent}", CultureInfo.InvariantCulture);
            values.Add(Math.BitDecrement(power));
            values.Add(exponent % 2 == 0 ? power : -power);
            values.Add(-Math.BitIncrement(power));
        }
        for (var bits = 1; bits <= 100; bits++)
        {
            foreach (var odd in (long[])[1, 3, 5, 15, 2469, 9_007_199_254_740_991])
            {
                var tie = Math.ScaleB(odd, -bits);
                values.Add(bits % 2 == 0 ? tie : -tie);
            }
        }
        for (var digits = 1; digits <= 15; digits++)
        {
            var power = Math.Pow(10.0, digits);
            values.Add(power - 0.5);
            values.Add(-(power - Math.ScaleB(1.0, -20)));
            values.Add(9.995 * power);
        }
        for (var bits = 1; bits <= 53; bits++)
            values.Add(
                bits % 2 == 0 ? 1.0 - Math.ScaleB(1.0, -bits) : Math.ScaleB(1.0, -bits) - 1.0
            );
        for (var i = 0; i < 500; i++)
        {
            values.Add(
                BitConverter.Int64BitsToDouble(random.NextInt64(long.MinValue, long.MaxValue))
            );
            var human = Math.Round(
                random.NextDouble() * Math.Pow(10.0, random.Next(-6, 22)),
                random.Next(0, 8)
            );
            values.Add(i % 2 == 0 ? human : -human);
        }
        return values;
    }

    static List<long> Longs(Random random)
    {
        List<long> values = [0, 1, -1, long.MinValue, long.MinValue + 1, long.MaxValue];
        for (long power = 10; power <= 1_000_000_000_000_000_000; power *= 10)
        {
            values.Add(power - 1);
            values.Add(-power);
            values.Add(power + 1);
        }
        for (var i = 0; i < 300; i++)
        {
            values.Add(random.NextInt64(long.MinValue, long.MaxValue));
            values.Add(random.Next(-1_000_000, 1_000_000));
        }
        return values;
    }
}
