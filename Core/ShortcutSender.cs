namespace DjiMic;

public static class ShortcutSender
{
    public static async Task<string?> Send(ushort[] keys, Func<ushort, bool, bool> emit,
        Func<ushort, bool> down, Func<bool> stillActive, Func<int, Task> delay)
    {
        if (keys.Length < 2) throw new ArgumentException(nameof(keys));
        const string failed = "Windows did not accept the shortcut.";
        int held = 0;
        bool released = true;
        try
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (!stillActive() || down(keys[i]))
                    return "Shortcut cancelled: focus changed or a key is held.";
                if (i == keys.Length - 1 && !keys.Take(i).All(down))
                    return "Windows did not confirm the modifier key.";
                if (!emit(keys[i], false)) return failed;
                held++;
                if (i == keys.Length - 2) await delay(25);
                else if (i == keys.Length - 1) await delay(70);
            }
        }
        finally
        {
            while (held > 0)
            {
                ushort k = keys[--held];
                if (!emit(k, true) && !emit(k, true)) released = false;
                if (held > 0) await delay(12);
            }
        }
        return released ? null : failed;
    }
}
