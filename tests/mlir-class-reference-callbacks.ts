type CRCV = {
  p(data: Uint8Array): void;
  d(): number;
};
type Handler = (error: Error | null, chunk: Uint8Array, final: boolean) => void;

const crc = (): CRCV => {
  let value = 0;
  return {
    p(data) { value += data.length; },
    d() { return value; }
  };
};

class ZipPassThrough {
  ondata!: Handler;
  private c: CRCV;
  constructor() { this.c = crc(); }
  push(chunk: Uint8Array, error: Error | null): void {
    this.c.p(chunk);
    this.ondata(error, chunk, true);
  }
}

const zip = new ZipPassThrough();
zip.ondata = (error, chunk, final) => {
  console.log(error === null, chunk.length, final);
  return chunk.length;
};
zip.push(new Uint8Array([3, 4]), null);
zip.push(new Uint8Array([]), new Error("failed"));
