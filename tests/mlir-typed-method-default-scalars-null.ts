export {};

class Builder {
    size(count: number | null = 7, clipped: boolean | null = true): number {
        return (count ?? 0) + (clipped ? 20 : 0);
    }
}

const builder = new Builder();
console.log(builder.size());
console.log(builder.size(null, null));
