const decoder = new TextDecoder();
export function decode(bytes: Uint8Array): string {
    return decoder.decode(bytes);
}
