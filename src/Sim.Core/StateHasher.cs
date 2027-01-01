namespace Tycoon.Sim.Core
{
    /// <summary>
    /// A 64-bit fingerprint of game state (FNV-1a over little-endian bytes). It finds drift between two honest
    /// runs. It is not a security feature: an online server must re-check every command itself.
    /// </summary>
    public sealed class StateHasher
    {
        private ulong _hash = 14695981039346656037UL;

        public ulong Value => _hash;

        public void Write(ulong value)
        {
            unchecked
            {
                for (int i = 0; i < 8; i++)
                {
                    _hash = (_hash ^ (byte)(value >> (i * 8))) * 1099511628211UL;
                }
            }
        }

        public void Write(long[] values, int count)
        {
            for (int i = 0; i < count; i++) Write(values[i]);
        }

        public void Write(long value) => Write(unchecked((ulong)value));
        public void Write(bool value) => Write(value ? 1UL : 0UL);
        public void Write(Fix value) => Write(value.Raw);
        public void Write(Money value) => Write(value.Cents);

        public void Write(string value)
        {
            Write((long)value.Length);
            foreach (char c in value) Write((ulong)c);
        }
    }
}
