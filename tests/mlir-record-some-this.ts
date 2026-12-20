type Row = { value: number };

class Rules {
  threshold: number = 3;

  hasLarge(rows: Row[]): boolean {
    return rows.some((row: Row): boolean => row.value > this.threshold);
  }
}

const rules = new Rules();
console.log(rules.hasLarge([{ value: 2 }, { value: 4 }]));
console.log(rules.hasLarge([{ value: 1 }, { value: 2 }]));
