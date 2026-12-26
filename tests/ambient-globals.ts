/// <reference path="./fixtures/ambient-host.d.ts" />
export {};
const host: any = globalThis;
declare function __externalCall(value: number): number;
declare function __externalValue(): unknown;
console.log(typeof __externalCall, typeof __externalValue);
try { __externalCall(1); } catch (error) { console.log(error instanceof ReferenceError); }
try { __externalValue(); } catch (error) { console.log(error instanceof ReferenceError); }
host.__externalCall = (value: number): number => value + 2;
console.log(__externalCall(4));
host.__tsnetHostValue = 3;
console.log(__tsnetHostValue, ++__tsnetHostValue, __tsnetHostValue++, __tsnetHostValue += 2);
__tsnetHostValue = undefined;
console.log(__tsnetHostValue ??= 8, __tsnetHostValue &&= 9, __tsnetHostValue ||= 10);
console.log(({ __tsnetHostValue }).__tsnetHostValue);
function shadow(__tsnetHostValue: number): number { return __tsnetHostValue + 1; }
console.log(shadow(20), __tsnetHostValue);
host.__tsnetHostFn = function(this: any, value = 1) { return this === undefined ? value + 10 : -1; };
host.__tsnetHostCall = host.__tsnetHostFn;
__tsnetHostFn = function(this: any, value = 1) { return this === undefined ? value + 10 : -1; };
console.log(__tsnetHostFn.name);
host.__tsnetHostTag = function(this: any, strings: TemplateStringsArray, value: number) { return this === undefined ? strings[0] + value : 'wrong receiver'; };
console.log(__tsnetHostFn(2), (__tsnetHostFn as any)(3), (__tsnetHostFn)?.(4), __tsnetHostCall(5));
console.log(__tsnetHostTag`tag:${6}`);
host.__tsnetHostOptional = undefined;
let effects = 0;
function effect(): number { effects++; return 1; }
console.log(__tsnetHostOptional?.(effect()), effects);
console.log(typeof __tsnetHostMissing, typeof (__tsnetHostMissing as number));
try { console.log(__tsnetHostMissing); } catch (error) { console.log(error instanceof ReferenceError); }
try { __tsnetHostMissing?.(effect()); } catch (error) { console.log(error instanceof ReferenceError, effects); }
try { __tsnetHostMissing`tag:${effect()}`; } catch (error) { console.log(error instanceof ReferenceError, effects); }
try { __tsnetHostLate = (host.__tsnetHostLate = 1, effect()); }
catch (error) { console.log(error instanceof ReferenceError, host.__tsnetHostLate, effects); }
console.log('late', __tsnetHostLate, effects);
host.__tsnetHostRemoved = 4;
try { __tsnetHostRemoved = (delete host.__tsnetHostRemoved, effect()); }
catch (error) { console.log(error instanceof ReferenceError, '__tsnetHostRemoved' in host, effects); }
Object.defineProperty(host, '__tsnetHostAccessor', {
    configurable: true,
    get() { console.log('get', this === host); return 7; },
    set(value) { console.log('set', this === host, value); }
});
console.log(__tsnetHostAccessor);
__tsnetHostAccessor = 11;
const previous = Object.getPrototypeOf(host);
const inherited = Object.create(previous, {
    __tsnetHostInherited: { value: 12, writable: true, configurable: true },
    __tsnetHostReadonly: { value: 12, writable: false, configurable: true },
    __tsnetHostGetter: { get() { return 12; }, configurable: true },
    __tsnetHostSetter: {
        get() { return this.saved; }, set(value) { this.saved = value; console.log('inherited setter', this === host); }, configurable: true
    }
});
Object.setPrototypeOf(host, inherited);
console.log(__tsnetHostInherited);
try { __tsnetHostInherited = 13; } catch (error) { console.log(error instanceof ReferenceError); }
console.log(__tsnetHostInherited, Object.hasOwn(host, '__tsnetHostInherited'));
try { __tsnetHostReadonly = 13; } catch (error) { console.log(error instanceof TypeError); }
try { __tsnetHostGetter = 13; } catch (error) { console.log(error instanceof TypeError); }
__tsnetHostSetter = 14;
console.log(__tsnetHostSetter, Object.hasOwn(host, '__tsnetHostSetter'));
Object.setPrototypeOf(host, previous);
async function suspended(): Promise<void> {
    console.log('await', __tsnetHostFn(await Promise.resolve(7)));
    console.log('await tag', __tsnetHostTag`tag:${await Promise.resolve(8)}`);
}
suspended();
