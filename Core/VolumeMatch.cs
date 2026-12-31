namespace DjiMic;

// Windows may deliver the volume event before or after the consumer HID report.
public sealed class VolumeMatch
{
    public const int WindowMs = 45;
    private readonly Queue<long> pending = new();
    private long? link;
    public bool Waiting => pending.Count != 0;

    public bool Volume(long now)
    {
        if (link is long time && now - time is >= 0 and <= WindowMs)
        {
            link = null;
            return true;
        }
        pending.Enqueue(now);
        return false;
    }

    public void Link(long now)
    {
        if (pending.TryPeek(out long time) && now - time is >= 0 and <= WindowMs)
            pending.Dequeue();
        else link = now;
    }

    public int Expire(long now)
    {
        int count = 0;
        while (pending.TryPeek(out long time) && now - time > WindowMs)
        {
            pending.Dequeue();
            count++;
        }
        return count;
    }
}
