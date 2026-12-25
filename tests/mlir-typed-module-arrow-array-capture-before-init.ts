const readBeforeInitialization = (buffer?: Uint8Array): number => {
    const read = (): number => buffer!.length;
    return read();
};

try {
    console.log(readBeforeInitialization());
} catch (error) {
    console.log((error as Error).name);
}
