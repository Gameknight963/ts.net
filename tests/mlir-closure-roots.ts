export {};
let state = 0;
const sink = console;
sink.log(() => ++state);
