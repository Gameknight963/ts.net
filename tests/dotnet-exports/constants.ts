import type { byte, int, ulong, float, char, short } from "dotnet";
import { Mode } from "./enums";

/** @dotnet MyLib.Numbers */
export const Limit: int = 42;
/** @dotnet MyLib.Numbers */
export const Size: byte = 255;
/** @dotnet MyLib.Numbers */
export const Minimum: short = -32768;
/** @dotnet MyLib.Numbers */
export const Flag: ulong = 18446744073709551615n;
/** @dotnet MyLib.Numbers */
export const Scale: float = 1.25;
/** @dotnet MyLib.Numbers */
export const Letter: char = 65;
/** @dotnet MyLib.Numbers */
export const Name: string = "hello";
/** @dotnet MyLib.Numbers */
export const Enabled: boolean = true;
/** @dotnet MyLib.Numbers */
export const DefaultMode: Mode = Mode.Warm;
/** @dotnet MyLib.Numbers+Math */
export const Pi: number = 3.125;
