using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Builder.Docker;

// Follows the plain output of "docker compose build" and "docker compose pull". A build names each
// step once and reports on it by its number from then on, so the names are kept here.
public sealed partial class DockerProgress
{
    private readonly Dictionary<string, Step> _steps = [];
    private readonly Dictionary<string, DockerImageProgress> _images = [];
    private readonly List<string> _order = [];
    private readonly Dictionary<string, double> _pulledLayers = [];
    private int _announced;

    public IReadOnlyList<DockerImageProgress> Images => _order.Select(name => _images[name]).ToArray();

    // A build says first how many images it makes, long before it names them all
    public int Total => Math.Max(_announced, _order.Count);

    // What a pull has brought so far. Docker does not say how much is still to come.
    public string? Downloaded => _pulledLayers.Count == 0 ? null : Megabytes(_pulledLayers.Values.Sum()) + " MB";

    // Returns the line when it says something by itself, and null when it only moved the progress on
    public string? Read(string line)
    {
        if (BuildLine().Match(line) is { Success: true } build) return ReadBuild(build.Groups["step"].Value, build.Groups["text"].Value);

        if (PullLine().Match(line) is { Success: true } pull)
        {
            var name = ShortImage(pull.Groups["image"].Value);
            var done = pull.Groups["state"].Value == "Pulled";
            Set(new DockerImageProgress { Name = name, Activity = done ? "ready" : "downloading", Since = Since(name), Done = done });

            return null;
        }

        if (LayerLine().Match(line) is { Success: true } layer)
        {
            if (layer.Groups["size"].Success)
            {
                var bytes = Bytes(layer.Groups["size"].Value);
                var id = layer.Groups["id"].Value;
                _pulledLayers[id] = Math.Max(bytes, _pulledLayers.GetValueOrDefault(id));
            }

            return null;
        }

        if (line.TrimEnd().EndsWith(" Building", StringComparison.Ordinal)) _announced++;

        return string.IsNullOrWhiteSpace(line) || StateLine().IsMatch(line) ? null : line.Trim();
    }

    private string? ReadBuild(string number, string text)
    {
        if (StepName().Match(text) is { Success: true } named)
        {
            Begin(number, named);

            return null;
        }

        // Steps before the first image, such as reading the build definition
        if (!_steps.TryGetValue(number, out var step)) return null;

        if (text.StartsWith("DONE", StringComparison.Ordinal) || text == "CACHED")
        {
            step.Amount = null;

            if (step.Saves)
            {
                foreach (var image in step.Positions.Keys) Set(_images[image] with { Step = null, Activity = "built", Amount = null, Done = true });
            }

            return null;
        }

        if (text.StartsWith("ERROR", StringComparison.Ordinal)) return $"{step.LastImage}: {text}";

        if (LayerProgress().Match(text) is { Success: true } layer)
        {
            step.Layers[layer.Groups["id"].Value] = (Bytes(layer.Groups["now"].Value), Bytes(layer.Groups["all"].Value));
            var now = step.Layers.Values.Sum(part => part.Now);
            var all = step.Layers.Values.Sum(part => part.All);

            Report(step, $"{Megabytes(now)} / {Megabytes(all)} MB");

            return null;
        }

        if (text.StartsWith("extracting ", StringComparison.Ordinal))
        {
            Report(step, "unpacking");

            return null;
        }

        // Output of the step's own command, after its time in seconds
        if (CommandOutput().Match(text) is { Success: true } output) return $"{step.LastImage}: {output.Groups["text"].Value.Trim()}";

        return null;
    }

    private void Begin(string number, Match named)
    {
        var image = named.Groups["image"].Value;
        var command = named.Groups["command"].Value;

        // The reports after an image was saved are not part of building it
        if (image == "internal" || command.StartsWith("resolving provenance", StringComparison.Ordinal)) return;

        if (!_steps.TryGetValue(number, out var step))
        {
            _steps[number] = step = new Step
            {
                LastImage = image,
                Activity = Describe(command),
                Saves = command.StartsWith("exporting", StringComparison.Ordinal),
                Since = Stopwatch.GetTimestamp(),
            };
        }

        // Images that start the same way share a step
        step.LastImage = image;
        step.Positions[image] = named.Groups["position"].Success ? named.Groups["position"].Value : null;

        if (_images.GetValueOrDefault(image) is not { Done: true }) Show(image, step);
    }

    // Docker works on several steps of an image at once; the one that reports is the one to show
    private void Report(Step step, string amount)
    {
        step.Amount = amount;

        foreach (var image in step.Positions.Keys.Where(image => !_images[image].Done)) Show(image, step);
    }

    private void Show(string image, Step step) => Set(new DockerImageProgress
    {
        Name = image,
        Step = step.Positions[image],
        Activity = step.Activity,
        Amount = step.Amount,
        Since = step.Since,
    });

    private void Set(DockerImageProgress image)
    {
        if (!_images.ContainsKey(image.Name)) _order.Add(image.Name);

        _images[image.Name] = image;
    }

    private long Since(string name) => _images.TryGetValue(name, out var known) ? known.Since : Stopwatch.GetTimestamp();

    private static string Describe(string command)
    {
        if (command.StartsWith("exporting", StringComparison.Ordinal)) return "saving the image";
        if (command.StartsWith("load ", StringComparison.Ordinal)) return "reading the build files";

        var (verb, rest) = command.Split(' ', 2) is [var first, var second] ? (first, second) : (command, string.Empty);

        return verb switch
        {
            "FROM" => $"base image {ShortImage(rest)}",
            "RUN" => Flags().Replace(rest, string.Empty).Trim(),
            "COPY" or "ADD" => "copying files",
            _ => command,
        };
    }

    // Without the registry's address and the checksum
    private static string ShortImage(string image)
    {
        var name = image.Trim().Split('@')[0];
        var slash = name.IndexOf('/');

        if (slash > 0 && name[..slash].Contains('.')) name = name[(slash + 1)..];

        return name.StartsWith("library/", StringComparison.Ordinal) ? name["library/".Length..] : name;
    }

    // Docker counts in thousands
    private static double Bytes(string size)
    {
        var match = Size().Match(size);
        var amount = double.Parse(match.Groups["amount"].Value, CultureInfo.InvariantCulture);

        return match.Groups["unit"].Value switch
        {
            "k" or "K" => amount * 1e3,
            "M" => amount * 1e6,
            "G" => amount * 1e9,
            _ => amount,
        };
    }

    private static string Megabytes(double bytes) => (bytes / 1e6).ToString(bytes < 10e6 ? "0.0" : "0", CultureInfo.InvariantCulture);

    private sealed class Step
    {
        public required string Activity { get; init; }
        public required bool Saves { get; init; }
        public required long Since { get; init; }
        public required string LastImage { get; set; }
        public string? Amount { get; set; }
        public Dictionary<string, string?> Positions { get; } = [];
        public Dictionary<string, (double Now, double All)> Layers { get; } = [];
    }

    [GeneratedRegex(@"\A#(?<step>\d+) (?<text>.+)\z")]
    private static partial Regex BuildLine();

    // "[api build 4/9] RUN ...", where the stage between the name and the position can be missing
    [GeneratedRegex(@"\A\[(?!\d+/\d+\])(?<image>[^\s\]]+)(?: (?!\d+/\d+\])[^\s\]]+)?(?: +(?<position>\d+/\d+))?\] (?<command>.+)\z")]
    private static partial Regex StepName();

    [GeneratedRegex(@"\Asha256:(?<id>\S+) (?<now>[\d.]+ ?[kKMG]?B) / (?<all>[\d.]+ ?[kKMG]?B)")]
    private static partial Regex LayerProgress();

    [GeneratedRegex(@"\A\d+\.\d+ (?<text>.*\S.*)\z")]
    private static partial Regex CommandOutput();

    // Older versions of Compose leave out the word "Image"
    [GeneratedRegex(@"\A\s*(?:Image )?(?<image>\S+) (?<state>Pulling|Pulled)\s*\z")]
    private static partial Regex PullLine();

    [GeneratedRegex(@"\A\s*(?<id>[0-9a-f]{12}) (?:Downloading\s+(?:\[[^\]]*\]\s*)?(?<size>[\d.]+ ?[kKMG]?B)|[A-Z]).*\z")]
    private static partial Regex LayerLine();

    [GeneratedRegex(@"\A\s*(?:Image )?\S+ +(?:Building|Built|Skipped\b.*)\s*\z")]
    private static partial Regex StateLine();

    // Such as --mount=type=cache,target=/root/.nuget
    [GeneratedRegex(@"\A(?:--\S+\s+)+")]
    private static partial Regex Flags();

    [GeneratedRegex(@"\A(?<amount>[\d.]+) ?(?<unit>[kKMG]?)B\z")]
    private static partial Regex Size();
}
