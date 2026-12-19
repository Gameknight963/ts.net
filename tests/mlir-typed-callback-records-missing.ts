interface Visitor { onBegin?: (value: number) => void }

function visit(visitor: Visitor): void {
    visitor.onBegin?.(3);
}

visit({});
