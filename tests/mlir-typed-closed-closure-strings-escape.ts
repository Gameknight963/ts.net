function edit(regex: string): { replace: (name: string, value: string) => string } {
  let source = regex;
  const obj = {
    replace: (name: string, value: string): string => {
      source = source.replace(name, value);
      return source;
    },
  };
  return obj;
}

const method = edit('abc').replace;
console.log(method('a', 'x'));
