type ByteHandler = (data: Uint8Array, final: boolean) => void;

class ByteStream {
    ondata?: ByteHandler;

    constructor(ondata?: ByteHandler) {
        this.ondata = ondata;
    }

    push(data: Uint8Array): void {
        if (!this.ondata) throw new Error('missing callback');
        this.ondata(data, false);
    }
}

const missing = new ByteStream();
let missingThrew = false;
try {
    missing.push(new Uint8Array([4]));
} catch {
    missingThrew = true;
}

let observed = 0;
const present = new ByteStream((data: Uint8Array, final: boolean): void => {
    observed = data[0] + (final ? 1 : 0);
});
present.push(new Uint8Array([9]));

console.log(missingThrew, observed);
