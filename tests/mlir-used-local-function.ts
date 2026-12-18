function makeReader(): () => number {
  const state: any = { count: 1 };
  function read(): number {
    return state.count;
  }
  return read;
}

console.log(makeReader()());
