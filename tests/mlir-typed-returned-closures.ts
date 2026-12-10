export {};

function make(base: number): (value: number) => number {
    return value => value + base;
}

function keep(base: number): (_: number) => number {
    return _ => base;
}

function identity(): (value: number) => number { return value => value; }
function subtract(base: number): (value: number) => number { return value => value - base; }

function argument(): number {
    console.log("extra argument");
    return 99;
}

const seven = make(7);
const ten = make(10);
const slots: number[] = new Array<number>(1);
const missing = keep(slots[0]);
const capturedless = identity();
const minusOne = subtract(1);
const minusTwo = subtract(2);

function beforeInitialization(): number {
    return later(argument());
}
try { console.log(beforeInitialization()); }
catch { console.log("uninitialized"); }
const later = keep(40);

function work(): number {
    let local = make(20);
    console.log(seven(5), ten(5), local(2), make(30)(3));
    // @ts-expect-error The extra argument is evaluated and ignored.
    console.log(local(3, argument()));
    // @ts-expect-error JavaScript supplies undefined for an omitted argument.
    console.log(local());
    console.log(missing(1));
    console.log(minusOne(9), minusTwo(9));
    console.log(capturedless(6), later(2));
    // @ts-expect-error Extra arguments to the factory are evaluated too.
    console.log(make(50, argument())(1));
    return local(4);
}

console.log(work());

type Notice = (value: number) => void;

function offsetNotice(callback: Notice, offset: number): Notice {
    return (value: number): void => { callback(value + offset); };
}

const firstNotice = offsetNotice((value: number): void => { console.log("first", value); }, 2);
const secondNotice = offsetNotice((value: number): void => { console.log("second", value); }, 7);
firstNotice(10);
secondNotice(10);
firstNotice(0);

function namedNotice(value: number): void { console.log("named", value); }
const thirdNotice = offsetNotice(namedNotice, 5);
thirdNotice(10);

function forwardNotice(callback: Notice): Notice {
    return (value: number): void => { callback(value); };
}
function printForwarded(value: number): void { console.log("forwarded", value); }
forwardNotice(printForwarded)(12);

function guardedNotice(offset: number, callback?: Notice): Notice {
    return (value: number): void => {
        if (callback) callback(value + offset);
    };
}

function printNotice(value: number): void { console.log("guarded", value); }
function printOtherNotice(value: number): void { console.log("other", value); }
const silentNotice = guardedNotice(90);
const activeNotice = guardedNotice(20, printNotice);
const otherNotice = guardedNotice(30, printOtherNotice);
silentNotice(1);
activeNotice(1);
otherNotice(1);
guardedNotice(40, undefined)(2);
