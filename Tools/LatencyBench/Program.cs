using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Rostok.Core;

// No Unity, sleeps or copied signal implementation. Logical latency is measured
// by executing the shipped Core at a fixed 60 Hz. Packet paths mirror
// PatternStreamSource.Read: dequeue/parse/accept -> Update -> processor -> flight.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const float dt = 1f / 60f;
var rows = new List<Result>();
rows.Add(Direct("channel_up_0.80", 0.8f, 0f));
rows.Add(Direct("channel_down_0.80", 0f, 0.8f));
rows.Add(Direct("channel_up_0.40", 0.4f, 0f));
rows.Add(Direct("channel_up_0.15", 0.15f, 0f));
rows.Add(Direct("channel_both_0.80", 0.8f, 0.8f));
rows.Add(Direct("channel_up_hold_300ms", 0.8f, 0f,
    new ChannelSettings { MinActivationSeconds = 0.3f }));
rows.Add(PacketStep(20));
rows.Add(PacketStep(100));
rows.Add(EmulatorStep(12345));

var report = new
{
    schema_version = 1,
    runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
    sample_hz = 60,
    dt_seconds = dt,
    timing = "First post-step sample is t=dt. Input changes just after t=0 sample; worst sampling phase. Warmup=120 frames. No render, sensor or transport wall-clock delay.",
    core_sha256 = CoreHash(),
    results = rows
};
foreach (var r in rows)
    Console.WriteLine($"{r.scenario,-28} state={Ms(r.state_ms),8} ms  velocity={Ms(r.velocity_ms),8} ms  state_frame={r.state_frame} velocity_frame={r.velocity_frame}");
Console.WriteLine("A null velocity for Both is expected: co-activation stops flight.");
if (args.Length == 2 && args[0] == "--json")
{
    File.WriteAllText(args[1], JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
    Console.WriteLine($"JSON: {args[1]}");
}
else if (args.Length != 0)
    throw new ArgumentException("Usage: dotnet run --project Tools/LatencyBench -c Release -- [--json path]");

static string Ms(double? ms) => ms?.ToString("F3", CultureInfo.InvariantCulture) ?? "null";

static FlightModel Flight() => new FlightModel(
    new FlightRoute(new[] { (0f, 0f), (100f, 0f) }),
    DifficultyProfile.For(DifficultyLevel.Gentle)) { ForwardEnabled = false };

static Result Direct(string name, float up, float down, ChannelSettings settings = null)
{
    var processor = new SignalProcessor(settings ?? new ChannelSettings());
    var flight = Flight();
    for (int n = 0; n < 120; n++) flight.Step(processor.Step(SignalFrame.Rest, dt), dt);
    return Measure(name, flight, () => processor.Step(new SignalFrame(up, down), dt));
}

static Result PacketStep(int intervalMs)
{
    var decoder = new PatternStreamDecoder();
    var processor = new SignalProcessor(new ChannelSettings());
    var flight = Flight();
    // Nominal device timestamps are independent of the phone's frame clock.
    long nextDeviceMs = 0;
    void Deliver(int frame, bool active)
    {
        double nowMs = frame * (double)dt * 1000;
        while (nextDeviceMs <= nowMs + 1e-4)
        {
            var packet = new GesturePacket { TimestampMs = 1_720_000_000_000L + nextDeviceMs };
            if (active) packet.Extension = 1f; else packet.Neutral = 1f;
            // Include serialization/parser cost and behavior, as in the runtime.
            if (GesturePacket.TryParse(packet.ToJson(), out var parsed)) decoder.Accept(parsed);
            nextDeviceMs += intervalMs;
        }
    }
    for (int frame = 0; frame < 120; frame++)
    {
        Deliver(frame, false);
        flight.Step(processor.Step(decoder.Update(dt), dt), dt);
    }
    int nextFrame = 120;
    return Measure($"pattern_clean_{intervalMs}ms", flight, () =>
    {
        Deliver(nextFrame++, true);
        return processor.Step(decoder.Update(dt), dt);
    });
}

static Result EmulatorStep(int seed)
{
    var emulator = new PatternStreamEmulator(seed);
    var decoder = new PatternStreamDecoder();
    var processor = new SignalProcessor(new ChannelSettings());
    var flight = Flight();
    ProcessedSignal Read()
    {
        emulator.Tick(dt);
        while (emulator.TryDequeue(out var json))
            if (GesturePacket.TryParse(json, out var packet)) decoder.Accept(packet);
        return processor.Step(decoder.Update(dt), dt);
    }
    for (int n = 0; n < 120; n++) flight.Step(Read(), dt);
    emulator.SetIntent(0.8f, 0f);
    return Measure($"pattern_emulator_seed_{seed}", flight, Read);
}

static Result Measure(string name, FlightModel flight, Func<ProcessedSignal> step)
{
    int? stateFrame = null, velocityFrame = null;
    // Both intentionally has no velocity; keep observing for a fixed horizon.
    for (int frame = 1; frame <= 180; frame++)
    {
        var signal = step();
        flight.Step(signal, dt);
        if (stateFrame == null && signal.State != ControlState.Rest) stateFrame = frame;
        if (velocityFrame == null && Math.Abs(flight.VerticalVelocity) > 1e-6f) velocityFrame = frame;
    }
    return new Result(name, stateFrame, velocityFrame,
        stateFrame * (double)dt * 1000, velocityFrame * (double)dt * 1000);
}

static string CoreHash()
{
    // Locate the source root both for dotnet run and direct execution of the dll.
    var root = new DirectoryInfo(AppContext.BaseDirectory);
    while (root != null && !Directory.Exists(Path.Combine(root.FullName, "Assets/Rostok/Scripts/Core"))) root = root.Parent;
    if (root == null) return "unavailable: run inside the repository";
    var core = Path.Combine(root.FullName, "Assets/Rostok/Scripts/Core");
    var manifest = new StringBuilder();
    foreach (var path in Directory.GetFiles(core, "*.cs", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
        manifest.Append(Path.GetRelativePath(core, path).Replace('\\', '/')).Append(':')
            .Append(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant()).Append('\n');
    return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(manifest.ToString()))).ToLowerInvariant();
}

record Result(string scenario, int? state_frame, int? velocity_frame, double? state_ms, double? velocity_ms);
