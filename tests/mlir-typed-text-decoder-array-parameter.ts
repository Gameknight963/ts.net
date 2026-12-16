const decoder = new TextDecoder();

function decode(bytes: Uint8Array, latin1: boolean): string {
    if (latin1) {
        let result = "";
        for (let i = 0; i < bytes.length; i += 2)
            result += String.fromCharCode.apply(null, bytes.subarray(i, i + 2) as unknown as number[]);
        return result;
    }
    return decoder.decode(bytes);
}

const backing = new Uint8Array([120, 65, 226, 156, 147, 121]);
console.log(decode(backing.subarray(1, 5), false));
console.log(decode(backing.subarray(3, 3), false));
console.log(decode(new Uint8Array([65, 66, 67]), false));
console.log(decode(backing.subarray(1, 5), true));
