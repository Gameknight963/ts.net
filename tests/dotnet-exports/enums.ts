/** @dotnet MyLib.Mode */
export enum Mode { Cold = -2, Warm, Hot = 1 << 4, Alias = Hot }
/** @dotnet MyLib.Controls+Bits */
export enum Bits { None = 0, Top = 0x80000000 }
/** @dotnet MyLib.Controls */
export function echo(value: Mode = Mode.Cold): Mode { return value; }
/** @dotnet MyLib.Controls */
export function warm(): Mode { return Mode["Warm"]; }
/** @dotnet MyLib.Controls */
export function bit(): Bits { return Bits.Top; }
