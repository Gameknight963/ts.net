export {};

const bytes = new Uint8Array([65]);
const dynamicBytes: any = bytes;
dynamicBytes[Symbol.iterator] = function* () {
    yield 66;
};
console.log(String.fromCharCode(...dynamicBytes).charCodeAt(0));
