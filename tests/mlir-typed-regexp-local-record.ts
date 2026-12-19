function makeRegex(): RegExp {
  return new RegExp('^x');
}

function check(value: string): boolean {
  const regex = makeRegex();
  const holder = { regex };
  return holder.regex.test(value);
}

console.log(check('x'), check('y'));
