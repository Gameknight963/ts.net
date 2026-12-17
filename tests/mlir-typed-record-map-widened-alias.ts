type Wide = { a: number; b: number };
type Narrow = { a: number };

const source: Narrow[] = [{ a: 1 }];
const mapped: Wide[] = source.map((row: Narrow): Wide => ({ a: row.a, b: 9 }));
const narrow: Narrow[] = mapped;
narrow.push({ a: 2 });
console.log(mapped.length, mapped[0].b, mapped[1].b);
