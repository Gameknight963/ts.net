let saved: (() => void) | undefined;
(function tick(): void {
    if (saved === undefined) {
        saved = tick;
        setTimeout(() => tick(), 0);
        return;
    }
    console.log("same function", saved === tick);
}());
