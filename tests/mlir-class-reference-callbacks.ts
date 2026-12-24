type CRCV = {
  p(data: Uint8Array): void;
  d(): number;
};
interface FlateError extends Error { code: number }
type Handler = (error: FlateError | null, chunk: Uint8Array, final: boolean) => void;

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
  protected process(chunk: Uint8Array<ArrayBuffer>, final: boolean): void {
    this.ondata(null, chunk, final);
  }
  push(chunk: Uint8Array, final?: boolean): void {
    this.c.p(chunk as Uint8Array<ArrayBuffer>);
    this.process(chunk as Uint8Array<ArrayBuffer>, final || false);
  }
}

const zip = new ZipPassThrough();
zip.ondata = (error: Error | null, chunk: Uint8Array, final: boolean) => {
  console.log(error === null, chunk.length, final);
  return chunk.length;
};
zip.push(new Uint8Array([3, 4]), true);
zip.push(new Uint8Array([]));
