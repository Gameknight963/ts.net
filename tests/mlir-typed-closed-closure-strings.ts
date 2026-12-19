function edit(regex: string | RegExp, flags: string = '') {
  let source: string = typeof regex === 'string' ? regex : regex.source;
  const obj = {
    replace: (name: string | RegExp, value: string | RegExp) => {
      const replacement: string = typeof value === 'string' ? value : value.source;
      source = source.replace(name, replacement);
      return obj;
    },
    label: (value: string | RegExp): string => {
      if ('string' !== typeof value) return value.source;
      return value;
    },
    getRegex: (): RegExp => new RegExp(source, flags),
  };
  return obj;
}

console.log(edit('abc').replace('a', 'x').getRegex().test('xbc'));
console.log(edit(/def/).replace('d', 'y').getRegex().test('yef'));
console.log(edit('abc').label('text'));
