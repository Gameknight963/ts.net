import type { long, ulong } from "dotnet";
import { WideNumbers } from "dotnet:Example";
import { Wide } from "dotnet:Config";

const high: ulong = 18446744073709551615n;
const precise: long = 9_007_199_254_740_993n;
console.log(Wide.increment(precise) === 9007199254740994n, Wide.signed(0n, 1n) === precise);
console.log(Wide.max() === high, Wide.minimum() === -9223372036854775808n);
console.log(Wide.divide(high, 2n) === 9223372036854775807n, Wide.high(high), Wide.high(1n));
console.log(Wide.shift(high, 63n) === 0n, Wide.mask(-1n) === 253n);
console.log(WideNumbers.Echo(9007199254740993n) === WideNumbers.Precise);
console.log(WideNumbers.Unsigned(high) === WideNumbers.Maximum, Wide.overflow() === 0n);
