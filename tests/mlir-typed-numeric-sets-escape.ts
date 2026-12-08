export {};

const numbers = new Set<number>();
numbers.add(1).add(2).add(3);
let result = 0;
numbers.forEach((value: number): void => {
    if (value === 1) {
        numbers.delete(2);
        numbers.add(4);
    }
    result = result * 10 + value;
});
console.log(result);
