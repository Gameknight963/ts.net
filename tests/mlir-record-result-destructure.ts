function decode(bytes: Uint8Array): { text: string; remainder: Uint8Array } {
  const text = bytes.length === 0 ? "" : String.fromCharCode(bytes[0]);
  return { text, remainder: bytes.subarray(1) };
}

export function read(): string {
  const { text, remainder } = decode(new Uint8Array([65, 66]));
  const { text: emptyText, remainder: emptyRemainder } = decode(new Uint8Array());
  return `${text}:${remainder.length}:${remainder[0]}:${emptyText.length}:${emptyRemainder.length}`;
}

console.log(read());
