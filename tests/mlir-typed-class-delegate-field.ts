type NumberHandler = (value: number) => number;
type TextHandler = (value: string) => string;
type FlagHandler = (value: boolean) => boolean;

class Entry {
    ondata!: NumberHandler;
    ontext!: TextHandler;
    onflag!: FlagHandler;

    push(value: number): number {
        if (!this.ondata) return -1;
        return this.ondata(value);
    }

    format(value: string): string {
        if (!this.ontext) return "missing";
        return this.ontext(value);
    }

    test(value: boolean): boolean {
        if (!this.onflag) return false;
        return this.onflag(value);
    }
}

function addOne(value: number): number { return value + 1; }
function timesTen(value: number): number { return value * 10; }
function negate(value: number): number { return -value; }
function identity(value: string): string { return value; }
function invert(value: boolean): boolean { return !value; }

const first = new Entry();
const second = new Entry();
first.ondata = addOne;
second.ondata = timesTen;
first.ontext = identity;
first.onflag = invert;
console.log(first.push(2), second.push(3), first.format("typed"), first.test(true));
first.ondata = negate;
console.log(first.push(4));
export {};