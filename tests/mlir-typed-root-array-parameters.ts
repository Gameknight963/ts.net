function distance(a: string, b: string): number {
  return a === b ? 0 : 1;
}

const closest = (query: string, items: readonly string[]): string => {
  let best = Infinity;
  let index = 0;
  for (let i = 0; i < items.length; i++) {
    const score = distance(query, items[i]);
    if (score < best) {
      best = score;
      index = i;
    }
  }
  return items[index];
};

function total(values: number[]): number {
  let result = 0;
  for (let i = 0; i < values.length; i++) result += values[i];
  return result;
}

console.log(closest('typescript', ['javascript', 'typescript', 'typewriter']));
const missing = closest('x', []);
console.log(missing, missing === undefined);
console.log(total([1, 2, 3]));
