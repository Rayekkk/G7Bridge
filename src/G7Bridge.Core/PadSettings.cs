namespace G7Bridge.Core;

// Settings stored in the controller itself, as GameSir Nexus changes them. Protocol from
// questionablesyntax/g7ctl (PROTOCOL.md) and broroeror/gamesir-linux-tools, both verified on hardware.
public enum PadSetting { ReportRate, Vibration, DockLight, DockAuto, Sleep }
public enum PadAccess { None, Reading, Ready, Saving, Failed }

// -1 (or "" / 0 for the profile) means not read yet or not understood.
public sealed record PadInfo
{
    public PadAccess Access { get; init; }
    public string Error { get; init; } = "";
    public string Firmware { get; init; } = "";
    public int Profile { get; init; }
    public int ReportRate { get; init; } = -1;   // 0 = 250 Hz, 1 = 500 Hz, 2 = 1000 Hz
    public int VibrationLeft { get; init; } = -1;
    public int VibrationRight { get; init; } = -1;
    public int DockLight { get; init; } = -1;
    public int DockAuto { get; init; } = -1;
    public int SleepMinutes { get; init; } = -1;
    // The profile's Aim and Tilt motion records (0x19C and 0x1BE, 0x22 bytes each), as hex.
    public string MotionAim { get; init; } = "";
    public string MotionTilt { get; init; } = "";
    // Standard buttons that no remap in the controller touches (PadButtonTables).
    public bool ButtonsChecked { get; init; }
    public PadButtons FastButtons { get; init; }
}

public static class PadProtocol
{
    public const byte FirmwareSelector = 0x09, ProfileSelector = 0x0B, DockBank = 0x20;
    public const ushort ProfileBlock = 0x20, DockBlock = 0x1F6, DockLightInUse = 0x1F8, MotionAim = 0x19C, MotionTilt = 0x1BE;
    public const byte MotionRecordLength = 0x22;
    public static readonly int[] Levels = [0, 25, 50, 75, 100];
    public static readonly int[] SleepChoices = [5, 10, 20];

    // GIP payloads of vendor message 0x0F; Windows adds the header (the "command" byte is its length).
    public static byte[] Query(byte selector) => [selector];
    public static byte[] Read(byte bank, ushort address, byte length) => [0x04, bank, (byte)(address >> 8), (byte)address, length];
    public static byte[] Write(byte bank, ushort address, byte value)
    {
        var p = new byte[60];
        p[0] = 0x03; p[1] = bank; p[2] = (byte)(address >> 8); p[3] = (byte)address; p[4] = 1; p[5] = value;
        return p;
    }

    public static bool IsAllowed(PadSetting setting, int value) => setting switch {
        PadSetting.Vibration or PadSetting.DockLight => Levels.Contains(value),
        PadSetting.ReportRate => value is 0 or 1,   // 1000 Hz stays in Nexus (see VendorProtocol.h)
        PadSetting.DockAuto => value is 0 or 1,
        PadSetting.Sleep => SleepChoices.Contains(value),
        _ => false
    };
    public static bool IsProfileSetting(PadSetting setting) => setting is PadSetting.Vibration or PadSetting.ReportRate;
    // Both grip motors carry one strength, like Nexus's single slider.
    public static (byte Bank, ushort Address)[] Targets(PadSetting setting, int profile) => setting switch {
        PadSetting.Vibration => [((byte)profile, 0x20), ((byte)profile, 0x21)],
        PadSetting.ReportRate => [((byte)profile, 0x30)],
        PadSetting.DockLight => [(DockBank, 0x1F9)],
        PadSetting.DockAuto => [(DockBank, 0x1F6)],
        _ => [(DockBank, 0x1F7)]
    };
    public static bool Holds(PadInfo info, PadSetting setting, int value) => setting switch {
        PadSetting.Vibration => info.VibrationLeft == value && info.VibrationRight == value,
        PadSetting.ReportRate => info.ReportRate == value,
        PadSetting.DockLight => info.DockLight == value,
        PadSetting.DockAuto => info.DockAuto == value,
        _ => info.SleepMinutes == value
    };

    // The answer's data when it belongs to this request, otherwise null (telemetry or a stale answer).
    public static byte[]? Answer(ReadOnlySpan<byte> answer, byte[] request)
    {
        if (answer.Length != 60) return null;
        if (request.Length == 1) return answer[0] == (byte)(request[0] + 1) ? answer[1..].ToArray() : null;
        if (request.Length == 5 && answer[0] == 0x05 && answer.Slice(1, 4).SequenceEqual(request.AsSpan(1, 4)))
            return answer.Slice(5, request[4]).ToArray();
        return null;
    }
    // UTF-16LE digits "0244" mean 2.4.4; later groups are not decoded.
    public static string Firmware(ReadOnlySpan<byte> data)
    {
        string text = System.Text.Encoding.Unicode.GetString(data[..(data.Length & ~1)]);
        int end = text.IndexOf('\0'); if (end >= 0) text = text[..end];
        return text.Length >= 4 && text[..4].All(char.IsAsciiDigit) ? $"{text[1]}.{text[2]}.{text[3]}" : "";
    }
    public static PadInfo WithProfileBlock(PadInfo info, ReadOnlySpan<byte> d) => info with {
        VibrationLeft = d[0] <= 100 ? d[0] : -1, VibrationRight = d[1] <= 100 ? d[1] : -1, ReportRate = d[16] <= 2 ? d[16] : -1 };
    public static PadInfo WithDockBlock(PadInfo info, ReadOnlySpan<byte> d) => info with {
        // With 0x1F8 at 0 the dock ignores 0x1F9 and Nexus shows 100 % (Nexus 2.5.24 analysis).
        DockAuto = d[0] <= 1 ? d[0] : -1, SleepMinutes = d[1] != 0 ? d[1] : -1, DockLight = d[2] == 0 ? 100 : d[3] <= 100 ? d[3] : -1 };
}

// Which standard buttons the Windows reading reports unchanged: those no remap in the active
// profile or the shared Shift layer (bank 5) touches. Layout from g7ctl PROTOCOL.md "Buttons".
public static class PadButtonTables
{
    public const ushort First = 0x42, LtKeycode = 0xD4, RtKeycode = 0xF0, StickModes = 0x155;
    public const byte ShiftBank = 5;
    public const int Length = RtKeycode - First + 1;
    public static readonly (ushort Offset, byte Length)[] Reads = [(0x42, 0x37), (0x79, 0x37), (0xB0, 0x37), (0xF0, 1)];
    // One 7-byte record per slot at 0x42 + 7n: 01 [keycode]; anything else is the factory function.
    private static readonly PadButtons[] Slots = [PadButtons.Up, PadButtons.Down, PadButtons.Left, PadButtons.Right, PadButtons.LB, PadButtons.RB,
        PadButtons.L3, PadButtons.R3, PadButtons.A, PadButtons.B, PadButtons.X, PadButtons.Y, PadButtons.Guide, PadButtons.View, PadButtons.Menu,
        PadButtons.Share, PadButtons.L4, PadButtons.L5, PadButtons.R4, PadButtons.R5];
    public static PadButtons? Native(byte code) => code switch {
        1 => PadButtons.Up, 2 => PadButtons.Down, 3 => PadButtons.Left, 4 => PadButtons.Right, 5 => PadButtons.LB, 6 => PadButtons.RB,
        7 => PadButtons.L3, 8 => PadButtons.R3, 9 => PadButtons.A, 0x0A => PadButtons.B, 0x0B => PadButtons.X, 0x0C => PadButtons.Y,
        0x0D => PadButtons.Guide, 0x0E => PadButtons.View, 0x0F => PadButtons.Menu, 0x10 => PadButtons.Share, 0x11 => PadButtons.L4,
        0x12 => PadButtons.R4, 0x1F => PadButtons.L5, 0x20 => PadButtons.R5, _ => null };
    // A remapped slot and the button it now produces are both unreliable in the Windows reading.
    public static PadButtons Remapped(ReadOnlySpan<byte> table)
    {
        PadButtons touched = 0;
        for (int n = 0; n < Slots.Length; n++) {
            var record = table.Slice(n * 7, 7);
            if (record[0] != 1 || Native(record[1]) == Slots[n]) continue;
            touched |= Slots[n] | (Native(record[1]) ?? 0);
        }
        foreach (var (at, own) in new[] { (LtKeycode, (byte)0x13), (RtKeycode, (byte)0x14) }) {
            byte code = table[at - First];
            if (code != 0 && code != own) touched |= Native(code) ?? 0;
        }
        return touched & ButtonRace.Standard;
    }
    public static PadButtons Fast(ReadOnlySpan<byte> profile, ReadOnlySpan<byte> shift, bool dpadSwapped, byte leftStickMode, byte rightStickMode)
    {
        // Stick output mode 3 sends directions or keys, which the table does not show.
        if (leftStickMode == 3 || rightStickMode == 3) return 0;
        var slow = Remapped(profile) | Remapped(shift);
        if (dpadSwapped) slow |= PadButtons.Up | PadButtons.Down | PadButtons.Left | PadButtons.Right;
        return ButtonRace.Standard & ~slow;
    }
}

// Windows service user-defined control codes (128-255) for the settings above.
public static class PadCommands
{
    public const int Refresh = 199;
    private static readonly (int Code, PadSetting Setting, int Value)[] Table = [
        (160, PadSetting.ReportRate, 0), (161, PadSetting.ReportRate, 1),
        (170, PadSetting.Vibration, 0), (171, PadSetting.Vibration, 25), (172, PadSetting.Vibration, 50), (173, PadSetting.Vibration, 75), (174, PadSetting.Vibration, 100),
        (180, PadSetting.DockLight, 0), (181, PadSetting.DockLight, 25), (182, PadSetting.DockLight, 50), (183, PadSetting.DockLight, 75), (184, PadSetting.DockLight, 100),
        (185, PadSetting.DockAuto, 0), (186, PadSetting.DockAuto, 1),
        (190, PadSetting.Sleep, 5), (191, PadSetting.Sleep, 10), (192, PadSetting.Sleep, 20)];
    public static IEnumerable<int> Codes => Table.Select(e => e.Code).Append(Refresh);
    public static (PadSetting Setting, int Value)? Parse(int code)
    {
        foreach (var e in Table) if (e.Code == code) return (e.Setting, e.Value);
        return null;
    }
    public static int Code(PadSetting setting, int value) => Table.First(e => e.Setting == setting && e.Value == value).Code;
}

// One command at a time, sent between session heartbeats. Each write is followed by a
// read-back; a missing or unexpected answer stops everything queued (g7ctl's pacing rules).
public sealed class PadConfigurator
{
    public const int AnswerTimeoutMilliseconds = 2000;
    // A freshly entered session answers heartbeats before reads (pyg7 settle(): 24 heartbeats, 6 s).
    public const int SettleMilliseconds = 6000, RetryMilliseconds = 10_000, AutomaticRetries = 2;
    private sealed record Step(Func<byte[]?> Build, Action<byte[]>? Answered);
    private readonly Queue<Step> steps = new();
    private Step? waiting;
    private byte[] sent = [];
    private long sentAt;
    private Func<string> finished = () => "";
    private readonly byte[] profileTable = new byte[PadButtonTables.Length], shiftTable = new byte[PadButtonTables.Length];
    private bool dpadSwapped;
    public PadInfo Info { get; private set; } = new();
    public Action<string>? Log;
    public bool Busy => waiting is not null || steps.Count != 0;
    public bool Waiting => waiting is not null;

    public void Refresh()
    {
        if (Busy) return;
        Info = Info with { Access = PadAccess.Reading, Error = "" };
        Ask(() => PadProtocol.Query(PadProtocol.FirmwareSelector), d => Info = Info with { Firmware = PadProtocol.Firmware(d) });
        AskProfile();
        AskProfileBlock(null);
        AskDockBlock(null);
        AskTable(() => Info.Profile, profileTable);
        AskTable(() => PadButtonTables.ShiftBank, shiftTable);
        Ask(() => Info.Profile is >= 1 and <= 4 ? PadProtocol.Read((byte)Info.Profile, PadButtonTables.StickModes, 0x21) : null,
            d => Info = Info with { ButtonsChecked = true, FastButtons = PadButtonTables.Fast(profileTable, shiftTable, dpadSwapped, d[0], d[0x20]) });
        // Diagnostics only, last so an unanswered read cannot cost the button check above.
        Ask(() => Info.Profile is >= 1 and <= 4 ? PadProtocol.Read((byte)Info.Profile, PadProtocol.MotionAim, PadProtocol.MotionRecordLength) : null,
            d => Info = Info with { MotionAim = Convert.ToHexString(d) });
        Ask(() => Info.Profile is >= 1 and <= 4 ? PadProtocol.Read((byte)Info.Profile, PadProtocol.MotionTilt, PadProtocol.MotionRecordLength) : null,
            d => Info = Info with { MotionTilt = Convert.ToHexString(d) });
        finished = () => $"Controller settings read: firmware {Info.Firmware}, profile {Info.Profile}; buttons read directly from Windows: {Info.FastButtons}; motion Aim {Info.MotionAim}, Tilt {Info.MotionTilt}.";
    }

    // False while another operation runs; the caller asks again later.
    public bool Set(PadSetting setting, int value)
    {
        if (!PadProtocol.IsAllowed(setting, value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (Busy) return false;
        Info = Info with { Access = PadAccess.Saving, Error = "" };
        bool profile = PadProtocol.IsProfileSetting(setting);
        if (profile) AskProfile();   // the pad's profile buttons may have changed it
        if (setting == PadSetting.DockLight) steps.Enqueue(new(() => PadProtocol.Write(PadProtocol.DockBank, PadProtocol.DockLightInUse, 1), null));
        for (int i = 0; i < PadProtocol.Targets(setting, 1).Length; i++) {
            int index = i;
            steps.Enqueue(new(() => {
                if (profile && Info.Profile is < 1 or > 4) return null;
                var (bank, address) = PadProtocol.Targets(setting, Info.Profile)[index];
                return PadProtocol.Write(bank, address, (byte)value);
            }, null));
        }
        void Verify() { if (!PadProtocol.Holds(Info, setting, value)) Fail("The controller did not keep the new value."); }
        if (profile) AskProfileBlock(Verify); else AskDockBlock(Verify);
        finished = () => $"Saved in the controller and read back: {setting} = {value}" + (profile ? $" (profile {Info.Profile})." : ".");
        return true;
    }

    // Called after a heartbeat; returns the next payload to send, if any.
    public byte[]? Tick(long now)
    {
        if (waiting is not null) {
            if (now - sentAt > AnswerTimeoutMilliseconds) Fail($"The controller did not answer {Convert.ToHexString(sent)}.");
            return null;
        }
        if (steps.Count == 0) {
            if (Info.Access is PadAccess.Reading or PadAccess.Saving) {
                Info = Info with { Access = PadAccess.Ready };
                Log?.Invoke(finished());
            }
            return null;
        }
        var step = steps.Dequeue();
        var payload = step.Build();
        if (payload is null) { Fail("The active controller profile is unknown."); return null; }
        if (step.Answered is not null) { waiting = step; sent = payload; sentAt = now; }
        return payload;
    }

    public void Accept(ReadOnlySpan<byte> answer)
    {
        if (waiting is null || PadProtocol.Answer(answer, sent) is not { } data) return;
        var step = waiting; waiting = null;
        step.Answered!(data);
    }

    public void Fail(string reason)
    {
        steps.Clear(); waiting = null;
        Info = Info with { Access = PadAccess.Failed, Error = reason };
        Log?.Invoke("Controller settings: " + reason + " Nothing further is sent until the next request.");
    }

    private void Ask(Func<byte[]?> build, Action<byte[]> answered) => steps.Enqueue(new(build, answered));
    private void AskProfile() => Ask(() => PadProtocol.Query(PadProtocol.ProfileSelector), d => {
        if (d[0] is >= 1 and <= 4) Info = Info with { Profile = d[0] };
        else Fail("The controller reported an unknown profile.");
    });
    private void AskProfileBlock(Action? then) => Ask(
        () => Info.Profile is >= 1 and <= 4 ? PadProtocol.Read((byte)Info.Profile, PadProtocol.ProfileBlock, 0x11) : null,
        d => { Info = PadProtocol.WithProfileBlock(Info, d); dpadSwapped = d[0x0B] != 0 || d[0x0C] != 0; then?.Invoke(); });
    private void AskTable(Func<int> bank, byte[] into)
    {
        foreach (var (offset, length) in PadButtonTables.Reads)
            Ask(() => bank() is >= 1 and <= 5 ? PadProtocol.Read((byte)bank(), offset, length) : null, d => d.CopyTo(into, offset - PadButtonTables.First));
    }
    private void AskDockBlock(Action? then) => Ask(
        () => PadProtocol.Read(PadProtocol.DockBank, PadProtocol.DockBlock, 4),
        d => { Info = PadProtocol.WithDockBlock(Info, d); then?.Invoke(); });
}
