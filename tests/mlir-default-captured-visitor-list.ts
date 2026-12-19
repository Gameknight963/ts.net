interface Entry {
    value: number;
}

interface Visitor {
    report?: (value: number) => void;
}

function dispatch(visitor: Visitor): void {
    visitor.report?.(7);
}

function collect(errors: Entry[] = []): number {
    let total = 1;
    dispatch({
        report: (value: number): void => {
            errors.push({ value });
            total += value;
        }
    });
    return total + errors.length;
}

const supplied: Entry[] = [];
console.log(collect(), collect(supplied), supplied[0].value);
