export {};

declare global {
    interface ErrorConstructor {
        captureStackTrace?: (target: object, constructor?: Function) => void;
    }
}

const report = (): number => {
    const result = { code: 7 };
    if (Error.captureStackTrace) Error.captureStackTrace(result, report);
    return result.code;
};
console.log(report());

function message(): string {
    console.log("building message");
    return "stop";
}

try { throw new Error(); } catch { console.log("caught no message"); }
try { throw new Error(""); } catch { console.log("caught empty message"); }
try { throw new Error(undefined); } catch { console.log("caught undefined message"); }

const errors = ["first default", "second default"];
function defaultMessage(index: number): string {
    console.log("lookup", index);
    return errors[index];
}
function touchArgument(label: string): 1 {
    console.log(label);
    return 1;
}
const describe = (index: number, supplied?: string | 0, keep?: 1): number => {
    const text = supplied || defaultMessage(index);
    if (!keep) throw new Error(text);
    console.log(text);
    return index;
};
try { describe(0); } catch { console.log("caught default message"); }
describe(1, 0, 1);
describe(1, -0, 1);
describe(0, "", 1);
describe(0, "custom", 1);
describe(1, void touchArgument("void argument"), touchArgument("last argument"));
throw new Error(message());
