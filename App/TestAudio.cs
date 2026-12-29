using System.Runtime.InteropServices;
using System.Text;

namespace DjiMic;

internal sealed class TestAudio : ITestAudio
{
    public AudioDevices Enumerate() => AudioDevices.Discover(
        Wasapi.ActiveIds(true).Select(id => Describe(id, true)),
        Wasapi.ActiveIds(false).Select(id => Describe(id, false)),
        Wasapi.DefaultOutputId());

    public void Capture(string id, AudioClipBuffer clip, CancellationToken stop) =>
        Wasapi.Capture(id, clip, stop);

    public void Play(string id, AudioClipBuffer clip, CancellationToken stop) =>
        Wasapi.Play(id, clip, stop);

    private static AudioEndpoint Describe(string id, bool capture)
    {
        const uint friendlyName = 13; // CM_DRP_FRIENDLYNAME
        var text = new StringBuilder(1024);
        uint bytes = (uint)text.Capacity * 2;
        string name = capture ? "Audio input" : "Audio output";
        string? parent = null;
        if (CM_Locate_DevNodeW(out uint node, @"SWD\MMDEVAPI\" + id, 0) == 0)
        {
            if (CM_Get_DevNode_Registry_PropertyW(node, friendlyName, out _, text, ref bytes, 0) == 0 &&
                text.Length > 0) name = text.ToString();
            text.Clear();
            if (capture && CM_Get_Parent(out uint usb, node, 0) == 0 &&
                CM_Get_Device_IDW(usb, text, (uint)text.Capacity, 0) == 0)
                parent = text.ToString();
        }
        return new(id, name, parent);
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Locate_DevNodeW(out uint node, string instance, uint flags);
    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Get_Parent(out uint parent, uint node, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_IDW(uint node, StringBuilder id, uint length, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_DevNode_Registry_PropertyW(uint node, uint prop, out uint type,
        StringBuilder value, ref uint length, uint flags);
}
