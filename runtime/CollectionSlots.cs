using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// Only the small first block grows. Later blocks keep insertion positions
// stable without copying the existing slots or allocating large slot arrays.
internal sealed class CollectionSlots
{
    internal const int BlockShift = 10, BlockSize = 1 << BlockShift, BlockMask = BlockSize - 1;
    readonly List<CollectionSlot[]> blocks;
    internal int Count {get; private set;}
    internal ReadOnlySpan<CollectionSlot[]> Blocks => CollectionsMarshal.AsSpan(blocks);
    internal CollectionSlots(int capacity = 0)
    {
        blocks = new(capacity == 0 ? 0 : (int)(((long)capacity + BlockMask) >> BlockShift));
        if (capacity != 0) blocks.Add(new CollectionSlot[Math.Min(capacity, BlockSize)]);
    }
    internal ref CollectionSlot this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)] get {
            if ((uint)index >= (uint)Count) throw new IndexOutOfRangeException();
            return ref blocks[index >> BlockShift][index & BlockMask];
        }
    }
    internal void Reserve()
    {
        if (Count == int.MaxValue) throw new OutOfMemoryException("Collection storage limit exceeded");
        if (blocks.Count == 0) {blocks.Add(new CollectionSlot[4]); return;}
        if (Count < BlockSize) {
            if (Count == blocks[0].Length) {
                var replacement = new CollectionSlot[Math.Min(BlockSize, blocks[0].Length * 2)];
                blocks[0].CopyTo(replacement, 0);
                blocks[0] = replacement;
            }
        } else if ((Count >> BlockShift) == blocks.Count) blocks.Add(new CollectionSlot[BlockSize]);
    }
    // Reserve must finish before a dictionary publishes the new position.
    internal void AddReserved(CollectionSlot entry)
    {
        blocks[Count >> BlockShift][Count & BlockMask] = entry;
        Count++;
    }
    internal void Add(CollectionSlot entry) {Reserve(); AddReserved(entry);}
}
