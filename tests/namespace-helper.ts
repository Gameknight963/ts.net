export namespace Library {
 export let value = 2;
 export function increment() {return ++value;}
 export namespace Nested {export const text = "nested";}
}
export namespace Library {export const read = () => value;}
namespace Hidden {export const value = 8;}
export default Hidden;

let calledSetter = false;
Object.defineProperty(Object.prototype, "unusedDefault", {
    configurable: true,
    set(value: number) { calledSetter = value === 8; },
});
namespace Unused {
    export const unusedDefault = 8;
}
Reflect.deleteProperty(Object.prototype, "unusedDefault");
if (!calledSetter) throw new Error("Expected the inherited setter to observe namespace initialization");
