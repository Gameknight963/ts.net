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
