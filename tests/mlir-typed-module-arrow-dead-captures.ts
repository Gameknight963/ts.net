export {};

const ByteArray = Uint8Array;
const bytes = new ByteArray([1, 2, 3]);

// This unused worker-style helper must not make `ByteArray` and `bytes` look
// captured by live code.
const deadWorkerFactory = (): unknown[] => [ByteArray, bytes];
const readFirstByte = (): number => bytes[0];

console.log(readFirstByte());
