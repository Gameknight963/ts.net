function nullValue(): null { return null; }
function noValue(): void {}
function numberValue(): number { return 23; }
function stringValue(): string { return 'text'; }
function booleanValue(): boolean { return true; }
function undefinedValue(): undefined { return undefined; }

const nullCallback: any = nullValue;
const voidCallback: any = noValue;
const numberCallback: any = numberValue;
const stringCallback: any = stringValue;
const booleanCallback: any = booleanValue;
const undefinedCallback: any = undefinedValue;
console.log(nullCallback() === null, voidCallback() === undefined,
    numberCallback(), stringCallback(), booleanCallback(), undefinedCallback() === undefined);

function echoNull(value: null): null {
    const copy: null = value;
    return copy;
}

function forward(value: null): null {
    return echoNull(value);
}

const callback: any = forward;
console.log(callback(null), callback(), callback(undefined), callback(3), forward(null));

const receiver: { isNull(value: null): boolean } = {
    isNull(value: null): boolean {
        return value === null;
    }
};
const dynamicReceiver: any = receiver;
console.log(receiver.isNull(null), dynamicReceiver.isNull(), dynamicReceiver.isNull(3));
