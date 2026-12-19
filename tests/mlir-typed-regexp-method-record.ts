function cachedIndentRegex(createRegex: (indent: number) => RegExp) {
  const cache: RegExp[] = [];
  return (indent: number) => {
    const index = Math.max(0, Math.min(3, indent - 1));
    let regex = cache[index];
    if (!regex) {
      regex = createRegex(index);
      cache[index] = regex;
    }
    return regex;
  };
}

function edit(regex: string | RegExp) {
  let source = typeof regex === 'string' ? regex : regex.source;
  const obj = {
    replace: (name: string | RegExp, value: string | RegExp) => {
      const replacement = typeof value === 'string' ? value : value.source;
      source = source.replace(name, replacement);
      return obj;
    },
    getRegex: () => new RegExp(source),
  };
  return obj;
}

const constructed = edit('start:part').replace('part', 'x').getRegex();

const pattern = {
  test: /^x/,
  make: (prefix: string): RegExp => new RegExp(prefix + 'x'),
  cached: cachedIndentRegex((indent: number): RegExp => new RegExp('^' + indent)),
  cached2: cachedIndentRegex((indent: number): RegExp => new RegExp('x' + indent)),
  constructed,
};

function matches(value: string): boolean {
  return pattern.test.test(value);
}

console.log(matches('x'), matches('y'), pattern.make('^').test('x'), pattern.cached(1).test('0'), pattern.cached2(1).test('x0'), pattern.constructed.test('start:x'));
