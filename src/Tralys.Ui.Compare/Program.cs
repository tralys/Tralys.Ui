using Tralys.Ui.Compare;

return args.Length == 0 ? Usage()
    : args[0] == "compare" ? Compare(args[1..])
    : args[0] == "noise" ? Noise(args[1..])
    : args[0] == "calibrate" ? CalibrateCapture(args[1..])
    : Usage();

static int Usage()
{
    Console.Error.WriteLine(
        """
        Usage:
          tralys-ui-compare compare --out <dir> --set <form> <before dir> <after dir> [--set ...]
                                    [--arm-a <name>] [--arm-b <name>] [--filter <routes>] [--known <file>]
                                    [--noise <noise file>] [--all]
          tralys-ui-compare noise --out <file> [--write <noise file>] [--scope repeat|driver] [--capture <words>]
                                  [--gpu <name>] <label>=<dir> <label>=<dir> ...
          tralys-ui-compare calibrate <dir>
        """
    );
    return 2;
}

static int Compare(string[] args)
{
    string? output = null,
        filter = null,
        known = null,
        noise = null;
    var (armA, armB) = ("Before", "After");
    var all = false;
    var sets = new List<(string Form, string A, string B)>();
    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--out" when i + 1 < args.Length:
                output = args[++i];
                break;
            case "--set" when i + 3 < args.Length:
                sets.Add((args[++i], Path.GetFullPath(args[++i]), Path.GetFullPath(args[++i])));
                break;
            case "--arm-a" when i + 1 < args.Length:
                armA = args[++i];
                break;
            case "--arm-b" when i + 1 < args.Length:
                armB = args[++i];
                break;
            case "--filter" when i + 1 < args.Length:
                filter = args[++i];
                break;
            case "--known" when i + 1 < args.Length:
                known = args[++i];
                break;
            case "--noise" when i + 1 < args.Length:
                noise = args[++i];
                break;
            case "--all":
                all = true;
                break;
            default:
                return Usage();
        }
    }

    if (output is null || sets.Count == 0)
        return Usage();

    var tolerances = noise is null ? Tolerances.FromEmbeddedNoise() : Tolerances.FromNoise(noise);
    var options = new RunOptions(armA, armB, tolerances);
    var routes = sets.SelectMany(set => Captures.Pair(set.Form, set.A, set.B, filter)).ToList();
    return Report.Run(output, routes, options, known, all);
}

static int Noise(string[] args)
{
    string? output = null,
        write = null,
        gpu = null,
        capture = null;
    var scope = "repeat";
    var runs = new List<(string Label, string Dir)>();
    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--out" when i + 1 < args.Length:
                output = args[++i];
                break;
            case "--write" when i + 1 < args.Length:
                write = args[++i];
                break;
            case "--gpu" when i + 1 < args.Length:
                gpu = args[++i];
                break;
            case "--scope" when i + 1 < args.Length && args[i + 1] is "repeat" or "driver":
                scope = args[++i];
                break;
            case "--capture" when i + 1 < args.Length:
                capture = args[++i];
                break;
            default:
                var equals = args[i].IndexOf('=');
                if (equals <= 0)
                    return Usage();
                runs.Add((args[i][..equals], Path.GetFullPath(args[i][(equals + 1)..])));
                break;
        }
    }

    return output is null ? Usage() : NoiseCommand.Run(output, write, scope, gpu, capture, runs);
}

static int CalibrateCapture(string[] args) =>
    args.Length == 1 ? Calibrate.Run(Path.GetFullPath(args[0])) : Usage();
