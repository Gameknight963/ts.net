export {};

const message: any = 42;
try {
    throw new Error(message);
} catch (error) {
    console.log((error as Error).message);
}
