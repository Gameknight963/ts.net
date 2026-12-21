export {};

const other = { value: 1 };

class Box {
  record = { other };

  read(): number {
    return this.record.other.value;
  }
}

const box = new Box();
other.value = 2;
console.log(box.read());
box.record.other.value = 3;
console.log(other.value);
