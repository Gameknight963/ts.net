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
