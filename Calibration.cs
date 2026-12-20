using System.Diagnostics;
using System.Text.Json;

namespace TriggerFix;

internal sealed record TriggerRange(int Min = 0, int Max = 100)
{
    public byte Apply(byte input)
    {
        double value = (input * 100.0 / 255 - Min) / (Max - Min);
        return (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);
    }

    public TriggerRange Validated() => Min >= 0 && Max <= 100 && Max > Min ? this : new();
}

internal sealed record Settings(TriggerRange Left, TriggerRange Right)
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TriggerFix", "settings.json");

    public static Settings Load()
    {
        try
        {
            var saved = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath));
            if (saved != null)
                return new(saved.Left?.Validated() ?? new(), saved.Right?.Validated() ?? new());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Debug.WriteLine(ex);
        }

        return new(new(), new());
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this));
        File.Move(FilePath + ".tmp", FilePath, overwrite: true);
    }
}

internal sealed class Calibration
{
    private enum Phase { Rest, Press, Hold, Release }

    private readonly Stopwatch timer = Stopwatch.StartNew();
    private readonly List<byte> samples = [];
    private readonly List<byte> peaks = [];
    private Phase phase;
    private byte resting;

    public string Prompt => phase switch
    {
        Phase.Rest => "Отпустите триггер",
        Phase.Press => $"Нажмите до упора ({peaks.Count + 1}/3)",
        Phase.Hold => $"Удерживайте до упора ({peaks.Count + 1}/3)",
        _ => "Отпустите триггер"
    };

    public TriggerRange? Read(byte value)
    {
        switch (phase)
        {
            case Phase.Rest:
                samples.Add(value);
                if (timer.ElapsedMilliseconds < 700)
                    break;
                // Recheck the resting position if the trigger was pressed during the sample.
                if (samples.Max() > 25)
                {
                    ResetSamples();
                    break;
                }
                resting = samples.Max() == 0 ? (byte)0 : (byte)Math.Min(25, Percentile(samples, 0.9) + 1);
                SetPhase(Phase.Press);
                break;
            case Phase.Press:
                if (value >= resting + 25)
                    SetPhase(Phase.Hold);
                break;
            case Phase.Hold:
                if (value < resting + 15)
                {
                    SetPhase(Phase.Press);
                    break;
                }
                // Ignore the movement into the hold and use the lower end of its stable readings.
                if (timer.ElapsedMilliseconds >= 650)
                    samples.Add(value);
                if (timer.ElapsedMilliseconds >= 1600 && samples.Count >= 12)
                {
                    peaks.Add(Percentile(samples, 0.1));
                    SetPhase(Phase.Release);
                }
                break;
            case Phase.Release:
                if (value <= resting + 12)
                {
                    if (peaks.Count < 3)
                        SetPhase(Phase.Press);
                    else
                    {
                        int min = (int)Math.Ceiling(resting * 100.0 / 255);
                        int max = peaks.Min() == 255 ? 100 : (int)Math.Floor((peaks.Min() - 3) * 100.0 / 255);
                        return new TriggerRange(min, Math.Max(min + 1, max));
                    }
                }
                break;
        }

        return null;
    }

    private void SetPhase(Phase next)
    {
        phase = next;
        ResetSamples();
    }

    private void ResetSamples()
    {
        samples.Clear();
        timer.Restart();
    }

    private static byte Percentile(List<byte> values, double fraction)
    {
        values.Sort();
        return values[(int)Math.Floor((values.Count - 1) * fraction)];
    }
}
