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
throw new Error(message());
