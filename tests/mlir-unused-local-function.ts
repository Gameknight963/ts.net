function run(): number {
  const state: any = { count: 1 };
  function unused(): number {
    return state.count;
  }
  return 42;
}

console.log(run());
