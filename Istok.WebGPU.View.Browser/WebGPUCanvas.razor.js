const views = new Map();

// Blazor invokes this module on the browser UI thread. WebGPU runs on threadId.
export async function initRenderJS(instance, canvas, threadId) {
    if (views.has(canvas.id)) return;
    const view = {
        instance, canvas, port: null, frame: 0, disposed: false,
        requestId: 0, pending: new Map(), resizing: false, resizeAgain: false
    };
    views.set(canvas.id, view);

    try {
        if (threadId !== 0) {
            if (!canvas.transferControlToOffscreen) {
                throw new Error('This browser does not support OffscreenCanvas transfer.');
            }
            const runtime = globalThis.getDotnetRuntime?.(0);
            const worker = runtime?.Module?.PThread?.pthreads[threadId];
            if (!worker) {
                throw new Error(`Cannot find the WebGPU worker for pthread ${threadId}.`);
            }
            const channel = new MessageChannel();
            view.port = channel.port1;
            view.port.onmessage = event => {
                const request = view.pending.get(event.data.requestId);
                if (request) {
                    view.pending.delete(event.data.requestId);
                    clearTimeout(request.timeout);
                    request.resolve();
                }
            };
            // Set the initial size before transferring ownership away from the DOM.
            canvas.width = window.innerWidth;
            canvas.height = window.innerHeight;
            const ready = waitForReply(view, 0);
            const offscreen = canvas.transferControlToOffscreen();
            worker.postMessage({
                type: 'istok-webgpu-canvas', id: canvas.id,
                canvas: offscreen, port: channel.port2
            }, [offscreen, channel.port2]);
            await ready;
        }

        view.resize = () => resizeCanvas(view).catch(error => fail(view, error));
        view.mouseDown = event => sendMouse(view, 'OnMouseDown', event);
        view.mouseUp = event => sendMouse(view, 'OnMouseUp', event);
        view.mouseMove = event => sendMouse(view, 'OnMouseMove', event);
        window.addEventListener('resize', view.resize);
        window.addEventListener('mousedown', view.mouseDown);
        window.addEventListener('mouseup', view.mouseUp);
        window.addEventListener('mousemove', view.mouseMove);
        await resizeCanvas(view);
        view.frame = window.requestAnimationFrame(time => render(view, time));
    } catch (error) {
        disposeRenderJS(canvas.id);
        throw error;
    }
}

function waitForReply(view, requestId) {
    return new Promise((resolve, reject) => {
        const timeout = setTimeout(() => {
            view.pending.delete(requestId);
            reject(new Error('The WebGPU worker did not acknowledge the canvas operation.'));
        }, 15000);
        view.pending.set(requestId, { resolve, reject, timeout });
    });
}

async function resizeCanvas(view) {
    // Coalesce resize events and never deliver an older size after a newer one.
    view.resizeAgain = true;
    if (view.resizing) return;
    view.resizing = true;
    try {
        while (view.resizeAgain && !view.disposed) {
            view.resizeAgain = false;
            const width = window.innerWidth;
            const height = window.innerHeight;
            if (view.port) {
                const requestId = ++view.requestId;
                const resized = waitForReply(view, requestId);
                view.port.postMessage({ type: 'resize', requestId, width, height });
                await resized;
            } else {
                view.canvas.width = width;
                view.canvas.height = height;
            }
            if (!view.disposed) {
                await view.instance.invokeMethodAsync('ResizeInBlazor', width, height);
            }
        }
    } finally {
        view.resizing = false;
    }
}

async function render(view, timeStamp) {
    if (view.disposed) return;
    try {
        // Wait for the previous managed frame to finish instead of building a queue.
        await view.instance.invokeMethodAsync('RenderInBlazor', timeStamp);
        if (!view.disposed) {
            view.frame = window.requestAnimationFrame(time => render(view, time));
        }
    } catch (error) {
        fail(view, error);
    }
}

function sendMouse(view, method, event) {
    view.instance.invokeMethodAsync(method, canvasMouseMoveArgs(event))
        .catch(error => fail(view, error));
}

function fail(view, error) {
    if (!view.disposed) console.error('WebGPU canvas callback failed:', error);
    disposeRenderJS(view.canvas.id);
}

export function disposeRenderJS(canvasId) {
    const view = views.get(canvasId);
    if (!view) return;
    view.disposed = true;
    views.delete(canvasId);
    window.cancelAnimationFrame(view.frame);
    window.removeEventListener('resize', view.resize);
    window.removeEventListener('mousedown', view.mouseDown);
    window.removeEventListener('mouseup', view.mouseUp);
    window.removeEventListener('mousemove', view.mouseMove);
    if (view.port) {
        view.port.postMessage({ type: 'dispose' });
        view.port.close();
    }
    for (const request of view.pending.values()) {
        clearTimeout(request.timeout);
        request.reject(new Error('WebGPU canvas was disposed.'));
    }
    view.pending.clear();
}

function canvasMouseMoveArgs(e) {
    return {
        ScreenX: e.screenX, ScreenY: e.screenY,
        ClientX: e.clientX, ClientY: e.clientY,
        MovementX: e.movementX, MovementY: e.movementY,
        OffsetX: e.offsetX, OffsetY: e.offsetY,
        AltKey: e.altKey, CtrlKey: e.ctrlKey,
        Button: e.button, Buttons: e.buttons, Bubbles: e.bubbles
    };
}
