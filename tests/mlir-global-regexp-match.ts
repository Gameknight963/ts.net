function run(): void {
  const ordinary: RegExp = new RegExp("a", "g");
  ordinary.lastIndex = 2;
  const first: string[] = "a b a".match(ordinary) || [];
  console.log(first.length, first.join("|"), ordinary.lastIndex);
  const each: RegExp = new RegExp("a", "g");
  ("a b a".match(each) || []).forEach((part: string): void => { console.log(part); });
  const absent: string[] = "bbb".match(ordinary) || [];
  console.log(absent.length, absent.join("|"), ordinary.lastIndex);

  const emptyUnicode: RegExp = new RegExp("", "gu");
  const empty: string[] = "\u{1F600}".match(emptyUnicode) || [];
  console.log(empty.length, empty.join("|"), emptyUnicode.lastIndex);

  const emptyUnits: RegExp = new RegExp("", "g");
  const units: string[] = "\u{1F600}".match(emptyUnits) || [];
  console.log(units.length, units.join("|"), emptyUnits.lastIndex);

  const captures: RegExp = new RegExp("(a)(b)", "g");
  const whole: string[] = "ab ab".match(captures) || [];
  console.log(whole.length, whole.join("|"));

  const sticky: RegExp = new RegExp("a", "gy");
  const adjacent: string[] = "aa ba".match(sticky) || [];
  console.log(adjacent.length, adjacent.join("|"), sticky.lastIndex);
}

run();
