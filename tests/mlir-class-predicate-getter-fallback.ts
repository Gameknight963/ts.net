type Row = { score: number };

class GetterMatcher {
    reads: number = 0;

    get limit(): number {
        this.reads++;
        return 2;
    }

    matches(rows: Row[]): boolean {
        return rows.some((row: Row): boolean => row.score > this.limit);
    }
}

const matcher = new GetterMatcher();
console.log(matcher.matches([{ score: 1 }, { score: 3 }, { score: 4 }]), matcher.reads);
