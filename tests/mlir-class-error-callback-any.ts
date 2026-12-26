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

function broadHandler(error: any, value: number): void {
    console.log(error === null ? value : -value);
}

const owner = new ErrorCallbackOwner(broadHandler);
owner.apply(null);
