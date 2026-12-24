export {};

const ByteArray = Uint8Array;
const bytes = new ByteArray([1, 2, 3]);
const hiddenWorkerFactory = (): unknown[] => [ByteArray, bytes];
const liveWorkerFactory = (): unknown[] => hiddenWorkerFactory();

console.log(liveWorkerFactory().length);
