type Input = { left: number; right: number };
type Output = { first: number; second: number; total: number };

const rows: Input[] = [{ left: 1, right: 2 }, { left: 5, right: 8 }];
const result: Output[] = rows.map((row: Input, index: number): Output => ({
    first: row.right + index,
    second: row.left,
    total: row.left + row.right,
}));
const alias: Output[] = result;
const secondAlias: Output[] = alias;

console.log(result.length, result[0].first, result[0].second, result[0].total);
console.log(result[1].first, result[1].second, result[1].total);
console.log(secondAlias[0].total, secondAlias[1].total);
console.log(rows[0].left, rows[0].right, rows[1].left, rows[1].right);
