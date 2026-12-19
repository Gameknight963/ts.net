function finish(early: boolean): void {
  try {
    if (early) return;
    console.log("fall through");
  } finally {
    console.log("finally");
  }
}

finish(true);
finish(false);
console.log(finish(false));

const valueReturning: () => void = () => 42;
console.log(valueReturning());
