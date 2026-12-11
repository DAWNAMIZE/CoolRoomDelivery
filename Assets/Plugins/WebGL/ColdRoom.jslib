/* Browser helpers for the ColdRoom WebGL build. */

mergeInto(LibraryManager.library, {
    $coldRoomSendMessage: function (bridge, method, value) {
        try {
            if (typeof SendMessage === "function") {
                SendMessage(bridge, method, value);
                return;
            }

            if (typeof Module !== "undefined" && Module && typeof Module.SendMessage === "function") {
                Module.SendMessage(bridge, method, value);
                return;
            }

            console.warn("[ColdRoom] SendMessage is not available in this build.");
        } catch (exception) {
            console.warn("[ColdRoom] SendMessage failed: " + exception);
        }
    },

    $coldRoomSetScannerStatus: function (state, message) {
        if (state && state.status) {
            state.status.textContent = message;
            state.status.style.display = "block";
        }
    },

    $coldRoomScannerFail: function (state, message) {
        if (!state || state.finished) {
            return;
        }

        state.finished = true;
        var bridge = state.bridge;
        var method = state.errorMethod;
        coldRoomScannerCleanup(state);
        coldRoomSendMessage(bridge, method, message || "The camera scanner failed.");
    },

    $coldRoomScannerCancel: function (state) {
        if (!state || state.finished) {
            return;
        }

        state.finished = true;
        var bridge = state.bridge;
        var method = state.cancelledMethod;
        coldRoomScannerCleanup(state);
        coldRoomSendMessage(bridge, method, "");
    },

    $coldRoomScannerFinish: function (state, rawValue) {
        if (!state || state.finished) {
            return;
        }

        state.finished = true;
        var bridge = state.bridge;
        var method = state.scannedMethod;
        var value = rawValue == null ? "" : String(rawValue);
        coldRoomScannerCleanup(state);
        coldRoomSendMessage(bridge, method, value);
    },

    $coldRoomScannerCleanup: function (state) {
        state.active = false;

        if (state.timer) {
            clearTimeout(state.timer);
            state.timer = null;
        }

        if (state.reader) {
            try {
                state.reader.stopContinuousDecode();
                state.reader.reset();
            } catch (exception) {
                /* The reader can already be torn down by the browser. */
            }
            state.reader = null;
        }

        if (state.stream) {
            try {
                var tracks = state.stream.getTracks();
                for (var i = 0; i < tracks.length; i++) {
                    tracks[i].stop();
                }
            } catch (exception) {
                /* Ignore browsers that have already released the stream. */
            }
            state.stream = null;
        }

        if (state.video) {
            try {
                state.video.pause();
                state.video.srcObject = null;
                state.video.removeAttribute("src");
            } catch (exception) {
                /* Ignore teardown races. */
            }
        }

        if (state.keyHandler) {
            document.removeEventListener("keydown", state.keyHandler, true);
            state.keyHandler = null;
        }

        if (state.overlay && state.overlay.parentNode) {
            state.overlay.parentNode.removeChild(state.overlay);
        }

        state.overlay = null;
        state.video = null;
        state.detector = null;
        state.status = null;

        if (window.__coldRoomScanner === state) {
            window.__coldRoomScanner = null;
        }
    },

    $coldRoomBuildScannerOverlay: function (state) {
        var overlay = document.createElement("div");
        overlay.id = "coldroom-scan-overlay";
        overlay.style.cssText =
            "position:fixed;left:0;top:0;right:0;bottom:0;z-index:2147483647;" +
            "display:flex;flex-direction:column;background:#04111b;color:#eaf7fb;" +
            "font-family:Arial,Helvetica,sans-serif;overflow:hidden;";

        var header = document.createElement("div");
        header.style.cssText =
            "display:flex;align-items:center;justify-content:space-between;" +
            "padding:16px 20px;background:#071924;border-bottom:1px solid #17303f;";

        var titleBox = document.createElement("div");
        var eyebrow = document.createElement("div");
        eyebrow.textContent = "PICKUP CONFIRMATION";
        eyebrow.style.cssText =
            "font-size:10px;letter-spacing:2px;font-weight:bold;color:#6fe7d7;";
        var title = document.createElement("div");
        title.textContent = "Scan the order barcode";
        title.style.cssText = "font-size:19px;font-weight:bold;margin-top:4px;";
        titleBox.appendChild(eyebrow);
        titleBox.appendChild(title);

        var cancel = document.createElement("button");
        cancel.type = "button";
        cancel.textContent = "Cancel";
        cancel.style.cssText =
            "border:1px solid #294958;background:rgba(255,255,255,0.03);color:#d5eaf2;" +
            "border-radius:11px;padding:10px 18px;font-size:13px;cursor:pointer;";
        cancel.onclick = function () {
            coldRoomScannerCancel(state);
        };

        header.appendChild(titleBox);
        header.appendChild(cancel);
        overlay.appendChild(header);

        var stage = document.createElement("div");
        stage.style.cssText =
            "position:relative;flex:1 1 auto;min-height:0;background:#000;overflow:hidden;";

        var video = document.createElement("video");
        video.setAttribute("autoplay", "");
        video.setAttribute("muted", "");
        video.setAttribute("playsinline", "");
        video.muted = true;
        video.style.cssText =
            "position:absolute;left:0;top:0;width:100%;height:100%;object-fit:cover;background:#000;";
        stage.appendChild(video);
        state.video = video;

        var shade = document.createElement("div");
        shade.style.cssText =
            "position:absolute;left:0;top:0;right:0;bottom:0;pointer-events:none;" +
            "box-shadow:inset 0 0 160px 40px rgba(2,10,16,0.55);";
        stage.appendChild(shade);

        var frame = document.createElement("div");
        frame.style.cssText =
            "position:absolute;left:50%;top:50%;width:72%;max-width:520px;height:34%;" +
            "min-height:150px;max-height:300px;transform:translate(-50%,-50%);" +
            "border:2px solid #6fe7d7;border-radius:18px;pointer-events:none;" +
            "box-shadow:0 0 0 9999px rgba(2,10,16,0.35),0 0 26px rgba(111,231,215,0.35);";
        stage.appendChild(frame);

        var corner = document.createElement("div");
        corner.style.cssText =
            "position:absolute;left:50%;top:50%;width:52px;height:2px;" +
            "transform:translate(-50%,-50%);background:#6fe7d7;opacity:0.65;" +
            "pointer-events:none;";
        stage.appendChild(corner);

        var status = document.createElement("div");
        status.textContent = "Starting the camera\u2026";
        status.style.cssText =
            "position:absolute;left:16px;right:16px;bottom:20px;text-align:center;" +
            "font-size:13px;color:#eaf7fb;background:rgba(4,17,27,0.82);" +
            "border:1px solid #1d3b49;border-radius:10px;padding:11px 14px;";
        stage.appendChild(status);
        state.status = status;

        overlay.appendChild(stage);

        var footer = document.createElement("div");
        footer.textContent = "Hold the rider's barcode inside the frame. Camera access stays on this device.";
        footer.style.cssText =
            "padding:12px 20px;text-align:center;font-size:11px;color:#7f9baa;" +
            "background:#071924;border-top:1px solid #17303f;";
        overlay.appendChild(footer);

        (document.body || document.documentElement).appendChild(overlay);
        state.overlay = overlay;

        state.keyHandler = function (event) {
            if (event.key === "Escape" || event.keyCode === 27) {
                event.preventDefault();
                coldRoomScannerCancel(state);
            }
        };
        document.addEventListener("keydown", state.keyHandler, true);
    },

    $coldRoomScannerErrorText: function (error) {
        if (!error) {
            return "The camera could not be opened.";
        }

        switch (error.name) {
            case "NotAllowedError":
            case "PermissionDeniedError":
            case "SecurityError":
                return "Camera access was denied. Allow camera access in the browser and try again.";
            case "NotFoundError":
            case "DevicesNotFoundError":
                return "No camera was found on this device.";
            case "NotReadableError":
            case "TrackStartError":
                return "The camera is already in use by another app.";
            case "OverconstrainedError":
            case "ConstraintNotSatisfiedError":
                return "This camera does not support the requested video mode.";
            default:
                return "The camera could not be opened: " + (error.message || error.name || "unknown error");
        }
    },

    $coldRoomLoadScript: function (source) {
        return new Promise(function (resolve, reject) {
            var existing = document.querySelector('script[src="' + source + '"]');
            if (existing) {
                if (existing.getAttribute("data-loaded") === "true") {
                    resolve();
                    return;
                }
                existing.addEventListener("load", function () { resolve(); });
                existing.addEventListener("error", function () {
                    reject(new Error("Script failed to load: " + source));
                });
                return;
            }

            var script = document.createElement("script");
            script.src = source;
            script.async = true;
            script.onload = function () {
                script.setAttribute("data-loaded", "true");
                resolve();
            };
            script.onerror = function () {
                reject(new Error("Script failed to load: " + source));
            };
            (document.head || document.documentElement).appendChild(script);
        });
    },

    $coldRoomStartZxing: function (state) {
        if (!state.active || !state.video) {
            return;
        }

        var ZXing = window.ZXing;
        if (!ZXing || !ZXing.BrowserMultiFormatReader) {
            coldRoomScannerFail(state, "The barcode decoder could not be loaded. Check your connection and try again.");
            return;
        }

        var hints = new Map();
        var formats = [
            ZXing.BarcodeFormat.QR_CODE,
            ZXing.BarcodeFormat.CODE_128,
            ZXing.BarcodeFormat.CODE_39,
            ZXing.BarcodeFormat.CODE_93,
            ZXing.BarcodeFormat.EAN_13,
            ZXing.BarcodeFormat.EAN_8,
            ZXing.BarcodeFormat.UPC_A,
            ZXing.BarcodeFormat.UPC_E,
            ZXing.BarcodeFormat.ITF,
            ZXing.BarcodeFormat.CODABAR,
            ZXing.BarcodeFormat.DATA_MATRIX
        ];
        hints.set(ZXing.DecodeHintType.POSSIBLE_FORMATS, formats);
        hints.set(ZXing.DecodeHintType.TRY_HARDER, true);

        try {
            state.reader = new ZXing.BrowserMultiFormatReader(hints, 250);
            coldRoomSetScannerStatus(state, "Point the camera at the barcode");
            state.reader.decodeContinuously(state.video, function (result) {
                if (state.active && result && result.text) {
                    coldRoomScannerFinish(state, result.text);
                }
            });
        } catch (exception) {
            coldRoomScannerFail(state, "The barcode decoder could not start: " + exception.message);
        }
    },

    $coldRoomLoadZxing: function (state) {
        if (!state.active || state.reader || state.zxingLoading) {
            return;
        }

        state.zxingLoading = true;
        coldRoomSetScannerStatus(state, "Loading the barcode decoder\u2026");

        coldRoomLoadScript("https://cdn.jsdelivr.net/npm/@zxing/library@0.21.3/umd/index.min.js")
            .catch(function () {
                return coldRoomLoadScript("https://unpkg.com/@zxing/library@0.21.3/umd/index.min.js");
            })
            .then(function () {
                if (state.active) {
                    coldRoomStartZxing(state);
                }
            })
            .catch(function (error) {
                coldRoomScannerFail(state,
                    "The barcode decoder could not be loaded. Check your connection and try again. " +
                    (error && error.message ? error.message : ""));
            });
    },

    $coldRoomScheduleNativeScan: function (state) {
        if (!state.active) {
            return;
        }

        state.timer = setTimeout(function () {
            coldRoomNativeScan(state);
        }, 220);
    },

    $coldRoomNativeScan: function (state) {
        if (!state.active) {
            return;
        }

        var video = state.video;
        if (!state.detector || !video || video.readyState < 2 || !video.videoWidth) {
            coldRoomScheduleNativeScan(state);
            return;
        }

        state.detector.detect(video)
            .then(function (codes) {
                if (!state.active) {
                    return;
                }

                if (codes && codes.length > 0 && codes[0].rawValue) {
                    coldRoomScannerFinish(state, codes[0].rawValue);
                    return;
                }

                coldRoomScheduleNativeScan(state);
            })
            .catch(function () {
                if (!state.active) {
                    return;
                }

                if (!state.zxingLoading) {
                    state.zxingLoading = true;
                    state.detector = null;
                    coldRoomLoadZxing(state);
                    return;
                }

                coldRoomScheduleNativeScan(state);
            });
    },

    $coldRoomStartDetection: function (state) {
        if (!state.active) {
            return;
        }

        var video = state.video;
        if (!video || video.readyState < 2 || !video.videoWidth) {
            state.timer = setTimeout(function () {
                coldRoomStartDetection(state);
            }, 120);
            return;
        }

        try {
            if (typeof window.BarcodeDetector === "function") {
                var formats = [
                    "qr_code", "code_128", "code_39", "code_93", "ean_13", "ean_8",
                    "upc_a", "upc_e", "itf", "codabar", "data_matrix"
                ];

                if (window.BarcodeDetector.getSupportedFormats) {
                    var supported = window.BarcodeDetector.getSupportedFormats();
                    if (supported && supported.length) {
                        var available = [];
                        for (var i = 0; i < formats.length; i++) {
                            if (supported.indexOf(formats[i]) >= 0) {
                                available.push(formats[i]);
                            }
                        }
                        if (available.length) {
                            formats = available;
                        }
                    }
                }

                state.detector = new window.BarcodeDetector({ formats: formats });
                coldRoomSetScannerStatus(state, "Point the camera at the barcode");
                coldRoomScheduleNativeScan(state);
                return;
            }
        } catch (exception) {
            state.detector = null;
        }

        coldRoomLoadZxing(state);
    },

    $coldRoomScannerStart: function (bridge, scannedMethod, cancelledMethod, errorMethod) {
        if (window.__coldRoomScanner && window.__coldRoomScanner.active) {
            coldRoomSendMessage(bridge, errorMethod, "A scan is already in progress.");
            return;
        }

        var state = {
            active: true,
            finished: false,
            bridge: bridge,
            scannedMethod: scannedMethod,
            cancelledMethod: cancelledMethod,
            errorMethod: errorMethod,
            stream: null,
            detector: null,
            reader: null,
            timer: null,
            video: null,
            overlay: null,
            status: null,
            keyHandler: null,
            zxingLoading: false
        };
        window.__coldRoomScanner = state;

        coldRoomBuildScannerOverlay(state);

        if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) {
            coldRoomScannerFail(state,
                "Camera access needs a secure page (HTTPS or localhost) and a browser with camera support.");
            return;
        }

        var constraints = {
            audio: false,
            video: {
                facingMode: { ideal: "environment" },
                width: { ideal: 1280 },
                height: { ideal: 720 }
            }
        };

        function onStream(stream) {
            if (!state.active) {
                try {
                    var tracks = stream.getTracks();
                    for (var i = 0; i < tracks.length; i++) {
                        tracks[i].stop();
                    }
                } catch (exception) {
                    /* Ignore late streams after cancel. */
                }
                return;
            }

            state.stream = stream;
            state.video.srcObject = stream;
            var playPromise = state.video.play();
            if (playPromise && typeof playPromise.then === "function") {
                playPromise.catch(function () {
                    coldRoomSetScannerStatus(state, "Tap the screen if the camera preview is paused.");
                });
            }

            coldRoomSetScannerStatus(state, "Starting the barcode detector\u2026");
            coldRoomStartDetection(state);
        }

        function onCameraError(error) {
            if (error && (error.name === "OverconstrainedError" || error.name === "ConstraintNotSatisfiedError")) {
                navigator.mediaDevices.getUserMedia({ audio: false, video: true })
                    .then(onStream)
                    .catch(function (retryError) {
                        coldRoomScannerFail(state, coldRoomScannerErrorText(retryError));
                    });
                return;
            }

            coldRoomScannerFail(state, coldRoomScannerErrorText(error));
        }

        navigator.mediaDevices.getUserMedia(constraints)
            .then(onStream)
            .catch(onCameraError);
    },

    $coldRoomScannerStop: function () {
        var state = window.__coldRoomScanner;
        if (!state) {
            return;
        }

        state.finished = true;
        coldRoomScannerCleanup(state);
    },

    /* Unity's WebGL linker matches DllImport("__Internal") names exactly. */
    GetViewportWidth: function () {
        return Math.round(window.innerWidth || document.documentElement.clientWidth || 0);
    },

    GetViewportHeight: function () {
        return Math.round(window.innerHeight || document.documentElement.clientHeight || 0);
    },

    GetDevicePixelRatio: function () {
        return window.devicePixelRatio || 1;
    },

    /* Kept for older builds that were wired with the prefixed names. */
    ColdRoom_GetViewportWidth: function () {
        return Math.round(window.innerWidth || document.documentElement.clientWidth || 0);
    },

    ColdRoom_GetViewportHeight: function () {
        return Math.round(window.innerHeight || document.documentElement.clientHeight || 0);
    },

    ColdRoom_GetDevicePixelRatio: function () {
        return window.devicePixelRatio || 1;
    },

    ColdRoom_StartBarcodeScanner: function (bridge, scannedMethod, cancelledMethod, errorMethod) {
        coldRoomScannerStart(
            UTF8ToString(bridge),
            UTF8ToString(scannedMethod),
            UTF8ToString(cancelledMethod),
            UTF8ToString(errorMethod));
    },

    StartBarcodeScanner: function (bridge, scannedMethod, cancelledMethod, errorMethod) {
        coldRoomScannerStart(
            UTF8ToString(bridge),
            UTF8ToString(scannedMethod),
            UTF8ToString(cancelledMethod),
            UTF8ToString(errorMethod));
    },

    ColdRoom_StopBarcodeScanner: function () {
        coldRoomScannerStop();
    },

    StopBarcodeScanner: function () {
        coldRoomScannerStop();
    }
});
