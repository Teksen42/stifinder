namespace Stifinder.Cli.Measuring;

/// <summary>A mean with its 95 % interval.</summary>
internal readonly record struct Estimate(double Value, double Low, double High);

internal static class Bootstrap
{
    /// <summary>Fixed, so the same results always give the same interval.</summary>
    public const int Seed = 20261225;

    public const int Resamples = 5000;

    /// <summary>
    /// The percentile bootstrap: draw as many values as there are, with replacement, and see how the mean moves.
    /// Each estimate starts from the same seed, so one more group in the report does not change the others.
    /// </summary>
    public static Estimate Mean(IReadOnlyList<double> values)
    {
        if (values.Count == 0)
        {
            return default;
        }

        var random = new Random(Seed);
        var means = new double[Resamples];
        for (var i = 0; i < Resamples; i++)
        {
            var sum = 0.0;
            for (var j = 0; j < values.Count; j++)
            {
                sum += values[random.Next(values.Count)];
            }

            means[i] = sum / values.Count;
        }

        return new(values.Average(), Statistics.Percentile(means, 0.025), Statistics.Percentile(means, 0.975));
    }
}

internal static class Statistics
{
    /// <summary>The value a share of the values lie below, on a straight line between the two nearest.</summary>
    public static double Percentile(IReadOnlyCollection<double> values, double share)
    {
        if (values.Count == 0)
        {
            return 0;
        }

        double[] sorted = [.. values.Order()];
        var position = share * (sorted.Length - 1);
        var below = (int)position;
        var above = Math.Min(below + 1, sorted.Length - 1);
        return sorted[below] + ((position - below) * (sorted[above] - sorted[below]));
    }

    /// <summary>How often a value from the first list is higher than one from the second. 1 is always, and 0.5 is a coin toss.</summary>
    public static double Separation(IReadOnlyCollection<double> high, IReadOnlyCollection<double> low)
    {
        if (high.Count == 0 || low.Count == 0)
        {
            return 0;
        }

        var right = high.Sum(one => low.Sum(other => one > other ? 1.0 : one == other ? 0.5 : 0));
        return right / ((double)high.Count * low.Count);
    }
}
