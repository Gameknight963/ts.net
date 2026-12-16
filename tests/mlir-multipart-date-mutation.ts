function run(): void {
    const date = new Date(2024, 0);
    date.setTime(0);
    console.log(date.getTime(), date.getFullYear());
}

run();
