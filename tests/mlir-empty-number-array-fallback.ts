function mixed(): string {
  const values = [];
  values[0] = 1;
  values[1] = 'text';
  return values.join(',');
}

function aliased(): number {
  const values = [];
  values[0] = 1;
  const alias = values;
  alias[1] = 2;
  return values[1];
}

console.log(mixed(), aliased());
