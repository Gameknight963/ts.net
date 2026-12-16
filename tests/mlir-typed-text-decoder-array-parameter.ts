const decoder = new TextDecoder();

function decode(bytes: Uint8Array): string {
    return decoder.decode(bytes);
}

const backing = new Uint8Array([120, 65, 226, 156, 147, 121]);
console.log(decode(backing.subarray(1, 5)));
console.log(decode(backing.subarray(3, 3)));
console.log(decode(new Uint8Array([65, 66, 67])));
