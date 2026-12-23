type Handler = (data: Uint8Array) => void;

class Consumer {
  handler!: Handler;
  invoke(data: Uint8Array): void {
    this.handler(data);
  }
}

function size(data: Uint8Array): number {
  return data.length;
}

const consumer = new Consumer();
consumer.handler = size;
const result = size(new Uint8Array([1, 2, 3]));
consumer.invoke(new Uint8Array([4, 5]));
console.log(result);
