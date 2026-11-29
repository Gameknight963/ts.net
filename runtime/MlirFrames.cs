using System;
using System.Collections.Generic;

public static partial class Js
{
    sealed class MlirCell(object value, bool initialized, bool constant)
    {
        internal object Value = value;
        internal bool Initialized = initialized;
        internal readonly bool Constant = constant;
    }
    sealed class MlirFrame(MlirFrame parent)
    {
        internal readonly MlirFrame Parent = parent;
        internal readonly MlirFrame Root = parent == null ? null : parent.Root ?? parent;
        internal readonly Dictionary<int, MlirCell> Cells = [];
        internal MlirCell Find(int symbol)
        {
            for (var frame = this; frame != null; frame = frame.Parent)
                if (frame.Cells.TryGetValue(symbol, out var cell)) return cell;
            throw new InvalidOperationException("Lexical binding has no environment");
        }
    }
    public static object MlirFrameCreate(object parent) => new MlirFrame(IsUndefined(parent) ? null : (MlirFrame)parent);
    public static object MlirFrameRoot(object environment)
    {
        var frame = (MlirFrame)environment; return frame.Root ?? frame;
    }
    public static void MlirFrameDeclare(object environment, int symbol, object value, bool initialized, bool constant)
        => ((MlirFrame)environment).Cells.Add(symbol, new MlirCell(value, initialized, constant));
    public static object MlirFrameRead(object environment, int symbol)
    {
        var cell = ((MlirFrame)environment).Find(symbol);
        CheckInitialized(cell.Initialized); return cell.Value;
    }
    public static void MlirFrameWrite(object environment, int symbol, object value, bool initialize)
    {
        var cell = ((MlirFrame)environment).Find(symbol);
        if (!initialize) CheckInitialized(cell.Initialized);
        if (cell.Constant && cell.Initialized) throw new InvalidOperationException("Cannot assign to a constant binding");
        cell.Value = value; cell.Initialized = true;
    }
    public static object MlirFrameClone(object environment)
    {
        var original = (MlirFrame)environment;
        var copy = new MlirFrame(original.Parent);
        foreach (var (symbol, cell) in original.Cells)
            copy.Cells.Add(symbol, new MlirCell(cell.Value, cell.Initialized, cell.Constant));
        return copy;
    }
}
