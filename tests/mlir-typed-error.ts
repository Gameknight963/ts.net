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

function makeError(text: string, useText: boolean): Error {
    if (useText) return new Error(text);
    return new Error();
}

{
    const first = makeError("typed error", true);
    const alias = first;
    const empty = makeError("ignored", false);
    console.log(first.message, empty.message.length, alias === first, empty !== first);
    try { throw alias; } catch (ignored) { console.log("caught alias"); }
    const effect = new Error(void message());
    console.log("void message length", effect.message.length);
}

function attachCode(code: number, keep: boolean): Error {
    const error = new Error("coded") as Error & { code?: number };
    const alias = error;
    console.log("before write", error.code);
    alias.code = code;
    console.log("after write", error.code, alias === error, alias.message);
    if (!keep) throw error;
    return error as Error;
}

function attachLabel(label: string): Error {
    const error = new Error("labelled") as Error & { label?: string };
    error.label = label;
    console.log(error.label);
    return error;
}

try { attachCode(7, false); } catch { console.log("caught coded error"); }
console.log(attachCode(3, true).message, attachLabel("secondary").message);

try { throw new Error(); } catch { console.log("caught no message"); }
try { throw new Error(); } catch (ignored) {}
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
const finalError = new Error(message());
throw finalError;
