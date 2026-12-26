function returnFromInfiniteLoop(): number {
  let value = 0;
  while (true) {
    if (value === 3) return value;
    value++;
  }
}

function breakFromInfiniteLoop(shouldBreak: boolean): number {
  let value = 0;
  while (true) {
    if (shouldBreak) break;
    value++;
    return value;
  }
  return value;
}

function continueInInfiniteLoop(): number {
  let value = 0;
  while (true) {
    value++;
    if (value < 3) continue;
    return value;
  }
}

console.log(returnFromInfiniteLoop(), breakFromInfiniteLoop(true), breakFromInfiniteLoop(false), continueInInfiniteLoop());
