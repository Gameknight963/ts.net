class Holder {
    comment?: string;

    constructor() {
        this.comment = null as any;
    }
}

const holder = new Holder();
console.log(holder.comment === null);
