let finish!: (value: number) => void;
const pending = new Promise<number>(resolve => { finish = resolve; });
const order: string[] = [];
queueMicrotask(() => { order.push('before'); });
const subscribers: Promise<number>[] = [];
for (let i = 0; i < 129; i++) {
    subscribers.push(pending.then(value => {
        if (i === 0) {
            order.push('first');
            pending.then(() => { order.push('late'); });
            queueMicrotask(() => { order.push('nested'); });
        }
        if (i === 128) order.push('last');
        return value + i;
    }));
}
finish(2);
finish(99);
order.push('sync');
queueMicrotask(() => { order.push('after'); });
Promise.all(subscribers).then(values => {
    console.log('values', values.length, values[0], values[128]);
    console.log('order', order.join(','));
});

let reject!: (reason: unknown) => void;
const failed = new Promise<number>((resolve, fail) => { reject = fail; });
const errors: Promise<string>[] = [];
errors.push(failed.then(() => 'unexpected', reason => 'a:' + reason));
errors.push(failed.then(() => 'unexpected', reason => { throw 'b:' + reason; }).catch(reason => String(reason)));
errors.push(failed.then(() => 'unexpected', reason => 'c:' + reason));
reject('bad');
Promise.all(errors).then(values => console.log('errors', values.join(',')));

let complete!: (value: number) => void;
const one = new Promise<number>(resolve => { complete = resolve; });
one.then(value => console.log('single', value));
complete(7);
one.then(value => console.log('settled', value));
new Promise<number>(resolve => { resolve(8); });
