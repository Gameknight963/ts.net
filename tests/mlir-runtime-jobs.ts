export {};
console.log("start");
queueMicrotask(console.log.bind(console, "microtask"));
Promise.resolve("promise").then(console.log);
setTimeout(console.log, 0, "timer");
console.log("end");
