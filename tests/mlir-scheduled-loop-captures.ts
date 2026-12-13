function scheduleLoop(): void {
    for (let i: number = 0; i < 3; i++) {
        setTimeout(() => console.log("iteration", i));
    }
}
scheduleLoop();
