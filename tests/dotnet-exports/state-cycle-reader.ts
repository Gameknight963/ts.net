import { read } from "./state-cycle";

export function viaOtherModule(): number { return read(); }
