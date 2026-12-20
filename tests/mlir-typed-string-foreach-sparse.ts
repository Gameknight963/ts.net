export {};
const values: string[] = new Array<string>(3);
values[1] = "middle";
values.forEach((value: string, index: number): void => console.log(index, value));
