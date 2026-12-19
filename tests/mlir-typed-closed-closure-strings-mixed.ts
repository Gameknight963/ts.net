function edit(regex: string | RegExp) {
  let source: string = typeof regex === 'string' ? regex : regex.source;
  const obj = {
    replace: (name: string | RegExp, value: string | RegExp) => {
      const replacement: string = typeof value === 'string' ? value : value.source;
      source = source.replace(name, replacement);
      return obj;
    },
    getRegex: (): RegExp => new RegExp(source),
  };
  return obj;
}

console.log(edit(/abc/).replace('a', 'x').getRegex().test('xbc'));
console.log(edit('def').replace(/d/, /y/).getRegex().test('yef'));
