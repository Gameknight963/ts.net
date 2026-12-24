interface Visitor { onBegin?: (value: number) => void }

(Object.prototype as any).onBegin = function (value: number): void {
    console.log(value);
};

function visit(visitor: Visitor): void {
    visitor.onBegin?.(3);
}

visit({});
