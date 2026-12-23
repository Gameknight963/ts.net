export {};

const lookup: Int32Array = new Int32Array(256);
for (let i: number = 0; i < lookup.length; i++) lookup[i] = i * 17;

type Checksum = { update(data: Uint8Array): void; finish(): number };

const makeChecksum = (initial: number): Checksum => {
    let state: number = initial;
    return {
        update(data): void {
            let next: number = state;
            for (let i: number = 0; i < data.length; i++) {
                next = lookup[(next & 255) ^ data[i]] ^ (next >>> 8);
            }
            state = next;
        },
        finish(): number { return state; }
    };
}

class Stream {
    private checksum!: Checksum;

    constructor(initial: number) {
        this.checksum = makeChecksum(initial);
    }

    push(data: Uint8Array): void { this.checksum.update(data); }
    result(): number { return this.checksum.finish(); }
}

const first = new Stream(-1);
const second = new Stream(3);
first.push(new Uint8Array([1, 2, 3, 127, 128, 255]));
second.push(new Uint8Array([9, 9]));
first.push(new Uint8Array([4, 5]));
console.log(first.result(), second.result());
