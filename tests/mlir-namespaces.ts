export {};
namespace Values {
    export let value = 1;
    export function read(): number { return value; }
    export function write(next: number): void { value = next; }
}
console.log(Values.read()); Values.write(5); console.log(Values.value, Values.read());
const captured = Values;
namespace Values { export const another = read() + 1; }
console.log(captured === Values, Values.another);
namespace Outer {
    export namespace Inner { export const value = 7; export function read(): number { return value; } }
}
console.log(Outer.Inner.value, Outer.Inner.read());
import Alias = Outer.Inner;
console.log(Alias === Outer.Inner, Alias.read());
enum Merged { First = 2 }
namespace Merged { export function read(): number { return Merged.First; } }
console.log(Merged.First, Merged.read());
