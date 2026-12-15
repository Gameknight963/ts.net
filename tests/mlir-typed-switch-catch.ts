export {};

function mark(label: string, value: number): number {
    console.log(label);
    return value;
}

function run(which: number): number {
    switch (which) {
        case 0:
            let points: number = 5;
        case 1:
            try {
                // @ts-expect-error The case can be entered before points is assigned.
                console.log(points);
            } catch {
                console.log("read before initialization");
            }
            break;
        case 2:
            try {
                points = mark("plain RHS", 3);
            } catch {
                console.log("plain write before initialization");
            }
            try {
                try {
                    // @ts-expect-error A compound write reads points first.
                    points += mark("compound RHS", 3);
                } catch {
                    console.log("caught compound read");
                    // @ts-expect-error This second read reaches the outer catch.
                    console.log(points);
                }
            } catch {
                console.log("caught within handler");
            }
    }
    return 0;
}

run(0);
run(1);
run(2);

function selector(which: number): number {
    try {
        switch (mark("discriminant", which)) {
            // @ts-expect-error The selector runs before the declaration.
            case mark("selector", key): break;
            default: let key: number = 7;
        }
    } catch {
        console.log("selector before initialization");
    }
    return 0;
}

selector(4);

function localFlow(): number {
    let total: number = 0;
    try {
        for (let i: number = 0; i < 5; i++) {
            if (i === 2) continue;
            if (i === 4) break;
            total += i;
        }
    } catch {
        console.log("unexpected catch");
    }
    return total;
}

console.log(localFlow());

function readValue(input: number): number {
    if (input === 0) throw new Error("empty");
    return 2 * input;
}

function readOrDefault(input: number): number {
    try {
        return readValue(input);
    } catch {
        return -1;
    }
}

function nestedReturn(input: number): number {
    try {
        try {
            if (input > 0) return readValue(input);
            if (input === 0) throw new Error("inner");
        } catch {
            return 4;
        }
        throw new Error("outer");
    } catch {
        return 5;
    }
}

function catchInLoop(limit: number): number {
    let total = 0;
    for (let i = 0; i < limit; i++) {
        try {
            if (i === 3) return total;
            total += readValue(i);
        } catch {
            total += 1;
        }
    }
    return total;
}

function runAction(action: (fail: boolean) => void): void {
    action(false);
    action(true);
}

runAction((fail: boolean): void => {
    try {
        if (fail) throw new Error("callback");
        return;
    } catch {
        console.log("caught callback");
        return;
    }
});

console.log(readOrDefault(3), readOrDefault(0));
console.log(nestedReturn(2), nestedReturn(0), nestedReturn(-1));
console.log(catchInLoop(2), catchInLoop(5));

function classifyCaughtError(which: number): number {
    const expected = new Error("same message") as Error & { code?: number };
    expected.code = 1;
    const unexpected = new Error("same message");
    const alias = expected;
    try {
        try {
            if (which === 0) return 0;
            if (which === 1) throw expected;
            throw unexpected;
        } catch (error) {
            if (alias !== error) throw error;
            return 1;
        }
    } catch (error) {
        if (error !== unexpected) {
            throw error;
        }
        return 2;
    }
}

function resumeAfterIdentityCatch(fail: boolean): number {
    const expected = new Error("stop");
    let value = 4;
    try {
        value += 1;
        if (fail) throw expected;
    } catch (error) {
        if (error !== expected) throw error;
        let addition = 2;
        value += addition;
    }
    return value * 2;
}

console.log(classifyCaughtError(0), classifyCaughtError(1), classifyCaughtError(2));
console.log(resumeAfterIdentityCatch(false), resumeAfterIdentityCatch(true));

function classifyStopToken(which: number): number {
    const first = new Object();
    const second = new Object();
    try {
        try {
            if (which === 1) throw first;
            if (which === 2) throw second;
        } catch (error) {
            if (error !== first) throw error;
            return 1;
        }
    } catch (error) {
        if (error !== second) throw error;
        return 2;
    }
    return 0;
}

function stopFromVisitor(fail: boolean): number {
    const stop = new Object();
    let total = 0;
    try {
        visitRangeForThrow({
            enter: (offset: number): void => {
                if (fail) throw stop;
                total += offset;
            },
            leave: (offset: number): void => { total += offset; }
        });
    } catch (error) {
        if (error !== stop) throw error;
        total += 10;
    }
    return total;
}

function visitRangeForThrow(visitor: { enter?: (offset: number) => void; leave?: (offset: number) => void }): void {
    function wrap(callback?: (offset: number) => void): (offset: number) => void {
        return callback ? (offset: number): void => { callback(offset); } : (): void => {};
    }
    const enter = wrap(visitor.enter);
    const leave = wrap(visitor.leave);
    enter(2);
    leave(7);
}

console.log(classifyStopToken(0), classifyStopToken(1), classifyStopToken(2));
console.log(stopFromVisitor(false), stopFromVisitor(true));

function swallowOnlyExpectedToken(which: number): number {
    const expected = new Object();
    try {
        if (which === 0) throw expected;
        if (which === 1) throw new Error("unexpected");
    } catch (error) {
        if (error !== expected) throw error;
    }
    return 10;
}

try { console.log("expected token", swallowOnlyExpectedToken(0)); }
catch { console.log("expected token leaked"); }
try { swallowOnlyExpectedToken(1); console.log("other exception swallowed"); }
catch { console.log("other exception escaped"); }
console.log("no exception", swallowOnlyExpectedToken(2));
