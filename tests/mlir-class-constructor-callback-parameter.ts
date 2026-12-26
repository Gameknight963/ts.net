type Handler = (value: number) => void;

class CallbackOwner {
    handler: Handler;
    bias: number;

    constructor(handler: Handler, bias: number) {
        this.handler = handler;
        this.bias = bias;
    }

    apply(value: number): void {
        this.handler(value + this.bias);
    }
}

const owner = new CallbackOwner((value: number): number => {
    console.log(value);
    return value + 100;
}, 4);
owner.apply(3);

class OptionalCallbackOwner {
    handler?: Handler;
    values: number[];

    constructor(handler?: Handler) {
        this.handler = handler;
        this.values = [];
    }

    apply(): void {
        if (this.values.length !== 0) throw new Error("unexpected values");
        if (!this.handler) throw new Error("missing callback");
        this.handler(9);
    }
}

const missing = new OptionalCallbackOwner();
try {
    missing.apply();
} catch {
    console.log("missing");
}

type ErrorHandler = (error: Error | null, value: number) => void;

class ErrorCallbackOwner {
    handler: ErrorHandler;

    constructor(handler: ErrorHandler) {
        this.handler = handler;
    }

    apply(error: Error | null): void {
        this.handler(error, 6);
    }
}

const errorOwner = new ErrorCallbackOwner((error: Error | null, value: number): void => {
    console.log(error === null ? value : -value);
});
errorOwner.apply(null);
errorOwner.apply(new Error("failure"));
