using System.Runtime.InteropServices;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;
using Nefarius.ViGEm.Client.Targets.Xbox360.Exceptions;

namespace TriggerFix;

[StructLayout(LayoutKind.Sequential)]
internal struct GamepadState
{
    private uint packet;
    public ushort Buttons;
    public byte LeftTrigger;
    public byte RightTrigger;
    public short LeftX;
    public short LeftY;
    public short RightX;
    public short RightY;
}

internal static class XInput
{
    [DllImport("xinput1_4.dll", ExactSpelling = true)]
    private static extern uint XInputGetState(uint index, out GamepadState state);

    [DllImport("xinput1_4.dll", ExactSpelling = true)]
    private static extern uint XInputSetState(uint index, in Vibration vibration);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Vibration(ushort Left, ushort Right);

    public static bool Read(int slot, out GamepadState state) => XInputGetState((uint)slot, out state) == 0;

    public static void Rumble(int slot, byte left, byte right)
    {
        XInputSetState((uint)slot, new((ushort)(left * 257), (ushort)(right * 257)));
    }
}

internal sealed class VirtualGamepad : IDisposable
{
    private readonly ViGEmClient client;
    private readonly IXbox360Controller target;
    private int pendingRumble = -1;

    public VirtualGamepad()
    {
        client = new ViGEmClient();
        try
        {
            target = client.CreateXbox360Controller();
            target.AutoSubmitReport = false;
            target.FeedbackReceived += OnFeedback;
            target.Connect();
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public bool TryGetSlot(out int slot)
    {
        try
        {
            slot = target.UserIndex;
            return true;
        }
        catch (Xbox360UserIndexNotReportedException)
        {
            slot = -1;
            return false;
        }
    }

    public void Copy(GamepadState input, byte left, byte right, int sourceSlot)
    {
        target.ButtonState = input.Buttons;
        target.LeftThumbX = input.LeftX;
        target.LeftThumbY = input.LeftY;
        target.RightThumbX = input.RightX;
        target.RightThumbY = input.RightY;
        target.LeftTrigger = left;
        target.RightTrigger = right;
        target.SubmitReport();

        int rumble = Interlocked.Exchange(ref pendingRumble, -1);
        if (rumble >= 0)
            XInput.Rumble(sourceSlot, (byte)(rumble >> 8), (byte)rumble);
    }

    private void OnFeedback(object sender, Xbox360FeedbackReceivedEventArgs args)
    {
        Interlocked.Exchange(ref pendingRumble, (args.LargeMotor << 8) | args.SmallMotor);
    }

    public void Dispose()
    {
        target.FeedbackReceived -= OnFeedback;
        try
        {
            target.Disconnect();
        }
        finally
        {
            client.Dispose();
        }
    }
}
