// Linked into dotnet.native.js so the receiver uses the same GL registry as Emdawn.
addToLibrary({
  $IstokWebGPUCanvas: {
    listening: false,
    prepare: function () {
      if (IstokWebGPUCanvas.listening) return;
      IstokWebGPUCanvas.listening = true;
      globalThis.addEventListener('message', function (event) {
        var data = event.data;
        if (!data || data.type !== 'istok-webgpu-canvas') return;
        var canvas = data.canvas;
        var port = data.port;
        var id = data.id;
        GL.offscreenCanvases[id] = { id: id, offscreenCanvas: canvas };
        port.onmessage = function (event) {
          var message = event.data;
          if (message.type === 'resize') {
            canvas.width = message.width;
            canvas.height = message.height;
            port.postMessage({ requestId: message.requestId });
          } else if (message.type === 'dispose') {
            delete GL.offscreenCanvases[id];
            port.close();
          }
        };
        port.postMessage({ requestId: 0 });
      });
    }
  },
  istok_webgpu_canvas_prepare__deps: ['$IstokWebGPUCanvas', '$GL', 'pthread_self'],
  istok_webgpu_canvas_prepare__sig: 'i',
  istok_webgpu_canvas_prepare: function () {
#if PTHREADS
    if (ENVIRONMENT_IS_PTHREAD) {
      IstokWebGPUCanvas.prepare();
      return _pthread_self();
    }
#endif
    return 0;
  }
});
