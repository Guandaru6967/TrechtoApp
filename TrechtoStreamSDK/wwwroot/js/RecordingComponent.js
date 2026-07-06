//#region \0rolldown/runtime.js
var e = Object.create, t = Object.defineProperty, n = Object.getOwnPropertyDescriptor, r = Object.getOwnPropertyNames, i = Object.getPrototypeOf, a = Object.prototype.hasOwnProperty, o = (e, t) => () => (t || (e((t = { exports: {} }).exports, t), e = null), t.exports), s = (e, i, o, s) => {
	if (i && typeof i == "object" || typeof i == "function") for (var c = r(i), l = 0, u = c.length, d; l < u; l++) d = c[l], !a.call(e, d) && d !== o && t(e, d, {
		get: ((e) => i[e]).bind(null, d),
		enumerable: !(s = n(i, d)) || s.enumerable
	});
	return e;
}, c = /* @__PURE__ */ ((n, r, a) => (a = n == null ? {} : e(i(n)), s(r || !n || !n.__esModule ? t(a, "default", {
	value: n,
	enumerable: !0
}) : a, n)))((/* @__PURE__ */ o(((e, t) => {
	(function(n, r) {
		typeof e == "object" && typeof t == "object" ? t.exports = r() : typeof define == "function" && define.amd ? define([], r) : typeof e == "object" ? e["video-stream-merger"] = r() : n["video-stream-merger"] = r();
	})(e, (function() {
		return function() {
			var e = {
				d: function(t, n) {
					for (var r in n) e.o(n, r) && !e.o(t, r) && Object.defineProperty(t, r, {
						enumerable: !0,
						get: n[r]
					});
				},
				o: function(e, t) {
					return Object.prototype.hasOwnProperty.call(e, t);
				},
				r: function(e) {
					typeof Symbol < "u" && Symbol.toStringTag && Object.defineProperty(e, Symbol.toStringTag, { value: "Module" }), Object.defineProperty(e, "__esModule", { value: !0 });
				}
			}, t = {};
			e.r(t), e.d(t, { VideoStreamMerger: function() {
				return n;
			} });
			class n {
				constructor(e) {
					this.width = 720, this.height = 405, this.fps = 25, this._streams = [], this._frameCount = 0, this.clearRect = !0, this.started = !1, this.result = null, this.supported = null, this._canvas = null, this._ctx = null, this._videoSyncDelayNode = null, this._audioDestination = null, this._audioCtx = null;
					let t = window.AudioContext || window.webkitAudioContext, n = !(!window.AudioContext || !new t().createMediaStreamDestination), r = !!document.createElement("canvas").captureStream;
					if (!(this.supported = n && r)) return;
					this.setOptions(e);
					let i = this._audioCtx = new t(), a = this._audioDestination = i?.createMediaStreamDestination();
					this._videoSyncDelayNode = i.createDelay(5), this._videoSyncDelayNode.connect(a), this._setupConstantNode(), this.started = !1, this.result = null, this._backgroundAudioHack();
				}
				setOptions(e) {
					e ||= {}, this._audioCtx = e.audioContext || new AudioContext(), this.width = e.width || this.width, this.height = e.height || this.width, this.fps = e.fps || this.fps, this.clearRect = e.clearRect === void 0 || e.clearRect;
				}
				setOutputSize(e, t) {
					this.width = e, this.height = t, this._canvas && (this._canvas.setAttribute("width", this.width.toString()), this._canvas.setAttribute("height", this.height.toString()));
				}
				getAudioContext() {
					return this._audioCtx;
				}
				getAudioDestination() {
					return this._audioDestination;
				}
				getCanvasContext() {
					return this._ctx;
				}
				_backgroundAudioHack() {
					if (this._audioCtx) {
						let e = this._createConstantSource(), t = this._audioCtx.createGain();
						t && e && (t.gain.value = .001, e.connect(t), t.connect(this._audioCtx.destination), e.start());
					}
				}
				_setupConstantNode() {
					if (this._audioCtx && this._videoSyncDelayNode) {
						let e = this._createConstantSource();
						if (e) {
							e.start();
							let t = this._audioCtx.createGain();
							t.gain.value = 0, e.connect(t), t.connect(this._videoSyncDelayNode);
						}
					}
				}
				_createConstantSource() {
					if (this._audioCtx) {
						if (this._audioCtx.createConstantSource) return this._audioCtx.createConstantSource();
						let e = this._audioCtx.createBufferSource(), t = this._audioCtx.createBuffer(1, 1, this._audioCtx.sampleRate);
						return t.getChannelData(0)[0] = 10, e.buffer = t, e.loop = !0, e;
					}
				}
				updateIndex(e, t) {
					typeof e == "string" && (e = { id: e }), t ??= 0;
					for (let n = 0; n < this._streams.length; n++) e.id === this._streams[n].id && (this._streams[n].index = t);
					this._sortStreams();
				}
				_sortStreams() {
					this._streams = this._streams.sort(((e, t) => e.index - t.index));
				}
				addMediaElement(e, t, n) {
					if ((n ||= {}).x = n.x || 0, n.y = n.y || 0, n.width = n.width || this.width, n.height = n.height || this.height, n.mute = n.mute || n.muted || !1, n.oldDraw = n.draw, n.oldAudioEffect = n.audioEffect, t instanceof HTMLVideoElement || t instanceof HTMLImageElement ? n.draw = (e, r, i) => {
						if (n.oldDraw) n.oldDraw(e, t, i);
						else {
							let r = n.width == null ? this.width : n.width, a = n.height == null ? this.height : n.height;
							e.drawImage(t, n.x, n.y, r, a), i();
						}
					} : n.draw = null, this._audioCtx && !n.mute) {
						let e = t._mediaElementSource || this._audioCtx.createMediaElementSource(t);
						t._mediaElementSource = e, e.connect(this._audioCtx.destination);
						let r = this._audioCtx.createGain();
						e.connect(r), (t instanceof HTMLVideoElement || t instanceof HTMLAudioElement) && t.muted ? (t.muted = !1, t.volume = .001, r.gain.value = 1e3) : r.gain.value = 1, n.audioEffect = (e, t) => {
							n.oldAudioEffect ? n.oldAudioEffect(r, t) : r.connect(t);
						}, n.oldAudioEffect = null;
					}
					this.addStream(e, n);
				}
				addStream(e, t) {
					if (typeof e == "string") return this._addData(e, t);
					t ||= {};
					let n = { isData: !1 };
					n.x = t.x || 0, n.y = t.y || 0, n.width = t.width, n.height = t.height, n.draw = t.draw || null, n.mute = t.mute || t.muted || !1, n.audioEffect = t.audioEffect || null, n.index = t.index == null ? 0 : t.index, n.hasVideo = e.getVideoTracks().length > 0, n.hasAudio = e.getAudioTracks().length > 0;
					let r = null;
					for (let t = 0; t < this._streams.length; t++) this._streams[t].id === e.id && (r = this._streams[t].element);
					r || (r = document.createElement("video"), r.autoplay = !0, r.muted = !0, r.playsInline = !0, r.srcObject = e, r.setAttribute("style", "position:fixed; left: 0px; top:0px; pointer-events: none; opacity:0;"), document.body.appendChild(r), r.play().catch(null), n.hasAudio && this._audioCtx && !n.mute && (n.audioSource = this._audioCtx.createMediaStreamSource(e), n.audioOutput = this._audioCtx.createGain(), n.audioOutput.gain.value = 1, n.audioEffect ? n.audioEffect(n.audioSource, n.audioOutput) : n.audioSource.connect(n.audioOutput), n.audioOutput.connect(this._videoSyncDelayNode))), n.element = r, n.id = e.id || null, this._streams.push(n), this._sortStreams();
				}
				removeStream(e) {
					typeof e == "string" && (e = { id: e });
					for (let t = 0; t < this._streams.length; t++) {
						let n = this._streams[t];
						e.id === n.id && (n.audioSource &&= null, n.audioOutput &&= (n.audioOutput.disconnect(this._videoSyncDelayNode), null), n.element && n.element.remove(), this._streams[t] = null, this._streams.splice(t, 1), t--);
					}
				}
				_addData(e, t) {
					t ||= {};
					let n = { isData: !0 };
					n.draw = t.draw || null, n.audioEffect = t.audioEffect || null, n.id = e, n.element = null, n.index = t.index == null ? 0 : t.index, this._videoSyncDelayNode && this._audioCtx && n.audioEffect && (n.audioOutput = this._audioCtx.createGain(), n.audioOutput.gain.value = 1, n.audioEffect(null, n.audioOutput), n.audioOutput.connect(this._videoSyncDelayNode)), this._streams.push(n), this._sortStreams();
				}
				_requestAnimationFrame(e) {
					let t = !1, n = setInterval((() => {
						!t && document.hidden && (t = !0, clearInterval(n), e());
					}), 1e3 / this.fps);
					requestAnimationFrame((() => {
						t || (t = !0, clearInterval(n), e());
					}));
				}
				start() {
					var e, t;
					this._canvas = document.createElement("canvas"), this._canvas.setAttribute("width", this.width.toString()), this._canvas.setAttribute("height", this.height.toString()), this._canvas.setAttribute("style", "position:fixed; left: 110%; pointer-events: none"), this._ctx = this._canvas.getContext("2d"), this.started = !0, this._requestAnimationFrame(this._draw.bind(this)), this.result = this._canvas?.captureStream(this.fps) || null;
					let n = this.result?.getAudioTracks()[0];
					n && ((e = this.result) == null || e.removeTrack(n));
					let r = this._audioDestination?.stream.getAudioTracks();
					r && r.length && ((t = this.result) == null || t.addTrack(r[0]));
				}
				_updateAudioDelay(e) {
					this._videoSyncDelayNode && this._audioCtx && this._videoSyncDelayNode.delayTime.setValueAtTime(e / 1e3, this._audioCtx.currentTime);
				}
				_draw() {
					var e;
					if (!this.started) return;
					this._frameCount++;
					let t = 0;
					this._frameCount % 60 == 0 && (t = performance.now());
					let n = this._streams.length, r = () => {
						if (n--, n <= 0) {
							if (this._frameCount % 60 == 0) {
								let e = performance.now();
								this._updateAudioDelay(e - t);
							}
							this._requestAnimationFrame(this._draw.bind(this));
						}
					};
					this.clearRect && ((e = this._ctx) == null || e.clearRect(0, 0, this.width, this.height)), this._streams.forEach(((e) => {
						e.draw ? e.draw(this._ctx, e.element, r) : (!e.isData && e.hasVideo && this._drawVideo(e.element, e), r());
					})), this._streams.length === 0 && r();
				}
				_drawVideo(e, t) {
					var n;
					let r = this.height, i = this.width, a = t.height || r, o = t.width || i, s = t.x || 0, c = t.y || 0;
					try {
						(n = this._ctx) == null || n.drawImage(e, s, c, o, a);
					} catch (e) {
						console.error(e);
					}
				}
				stop() {
					var e, t;
					this.started = !1, this._canvas = null, this._ctx = null, this._streams.forEach(((e) => {
						e.element && e.element.remove();
					})), this._streams = [], (e = this._audioCtx) == null || e.close(), this._audioCtx = null, this._audioDestination = null, this._videoSyncDelayNode = null, (t = this.result) == null || t.getTracks().forEach(((e) => {
						e.stop();
					})), this.result = null;
				}
				destroy() {
					this.stop();
				}
			}
			return typeof window < "u" && (window.VideoStreamMerger = n), t;
		}();
	}));
})))()), l = 0, u = null, d = "", f = "", p = "", m = "", h = "", g = "video/webm", _ = 0, v = 4 * 1024 * 1024, y = 3, ee = "uploadLock", b = 0, x = !1, S = new Blob([], { type: g }), C = 0, w = null, T = !1, E = null, te = new c();
console.log("merer : ", te);
async function ne() {
	D(), await fe();
}
async function re() {
	await pe();
}
function ie() {
	me();
}
function ae() {
	he();
}
function oe({ recordingid: e, meetingid: t, userid: n, participantid: r, endpoint: i, recordingsession: a }) {
	f = e, d = t, p = r, m = n, h = i, E = a, console.log("Parameters: ", {
		recordingid: e,
		meetingid: t,
		userid: n,
		participantid: r,
		endpoint: i,
		recordingsession: a
	});
}
function D() {
	u = new WebSocket(h), u.addEventListener("open", async (e) => {
		await de(e);
	}), u.addEventListener("close", (e) => {
		ue(e);
	}), u.addEventListener("error", (e) => {}), u.addEventListener("message", (e) => {
		console.log("Message from server ", e.data), le(e.data);
	});
}
async function se(e) {
	return u ? (await E.invokeMethodAsync("OnJsBytesUploaded", e.size), u.send(await e.arrayBuffer()), !0) : !1;
}
async function ce() {
	console.log("sending recording complete..."), u.send(JSON.stringify({
		MeetingId: d,
		Data: d,
		RecordingId: f,
		UserId: m,
		Message: "CompleteRecordingStream"
	})), console.log("sent recording complete"), T = !1, await u.close();
}
function O() {
	if (T == 0 && x == 0) {
		var e = {
			MeetingId: d,
			Data: JSON.stringify({
				MeetingId: d,
				ParticipantId: p,
				RecordingId: f,
				UserId: m
			}),
			Message: "StartRecordingStream"
		};
		u.send(JSON.stringify(e)), T = !0;
	}
}
function le(e) {
	console.log("the message ", e);
}
async function ue(e) {
	console.log(u.readyState, WebSocket.OPEN, u.readyState != WebSocket.OPEN), T && u.readyState != WebSocket.OPEN && D(), await E.invokeMethodAsync("OnJsSocketClosed", !0);
}
async function de(e) {
	O(), await E.invokeMethodAsync("OnJsSocketOpened"), await A();
}
var k = !1;
async function A() {
	k || w.state == "recording" && u.readyState == WebSocket.OPEN && (await E.invokeMethodAsync("OnJSRecordingReady"), k = !0);
}
async function fe() {
	w || (w = new MediaRecorder(q), w.ondataavailable = async (e) => {
		if (await E.invokeMethodAsync("OnJsBytesRecorded", e.data.size), T && (l += e.data.size, e.data.size > 0 && !x)) for (console.log("adding to buffer"), S = new Blob([S, e.data], { type: g }), console.log("buffer size now is :", S.size), C += e.data.size; C >= v && u.readyState == WebSocket.OPEN;) {
			console.log("buffer before cut: ", S.size);
			let e = S.slice(0, v);
			S = S.slice(v), console.log("buffer cut to  size :  ", S.size), C -= v, await j(e, _, !1), _ += e.size;
		}
	}, w.start(1500), w.onstop = () => {}, w.onerror = async (e) => {
		E && await E.invokeMethodAsync("OnJsRecordingError");
	}, E && (await E.invokeMethodAsync("OnJsRecordingStarted"), await A()));
}
async function pe() {
	for (w.stop(), x = !0; b > 0;) await new Promise((e) => setTimeout(e, 100));
	S.size > 0 && (console.log("uploading final bytes of the stream"), await j(S, _, !0) && (_ += S.size, S = new Blob([], { type: g }), ce())), x = !1;
}
function me() {
	w.pause();
}
function he() {
	w.resume();
}
async function j(e, t, n) {
	let r = t + e.size - 1, i = n ? r + 1 : "*";
	console.log(`bytes ${t}-${r}/${i}`);
	let a = 0, o = !1;
	return await navigator.locks.request(ee, async () => {
		for (b++; a < y && !o;) try {
			console.log("uploading chunk of size :", e.size), o = await se(e);
		} catch (e) {
			if (a++, a < y) await new Promise((e) => setTimeout(e, a * 1e3));
			else throw e;
		}
		b--;
	}), o;
}
function ge() {}
function _e(e, t) {}
function ve() {}
var M = null, N = null, P = 0, F = 0, I = null, L = null, R = /* @__PURE__ */ new Map(), z = null, B = null, V = 0, H = null, U = null, W = -1, G = -1, K = null, q = null;
function ye(e, t, n, r) {
	let i = Math.min(1, n / e, r / t), a = Math.round(e * i), o = Math.round(t * i);
	return {
		x: Math.round((n - a) / 2),
		y: Math.round((r - o) / 2),
		w: a,
		h: o
	};
}
function J() {
	let e = z, t = null;
	e && e.readyState >= 2 && e.videoWidth > 0 && ((e.videoWidth !== W || e.videoHeight !== G) && (W = e.videoWidth, G = e.videoHeight, K = ye(W, G, P, F)), t = K), t && t.x === 0 && t.y === 0 && t.w === P && t.h === F || (N.fillStyle = "#000", N.fillRect(0, 0, P, F)), t && N.drawImage(e, t.x, t.y, t.w, t.h);
}
function Y() {
	H != null && z?.cancelVideoFrameCallback && z.cancelVideoFrameCallback(H), H = null, U != null && cancelAnimationFrame(U), U = null;
}
function X() {
	let e = V, t = z;
	if (!t) {
		J();
		return;
	}
	typeof t.requestVideoFrameCallback == "function" ? H = t.requestVideoFrameCallback(() => {
		e === V && (J(), X());
	}) : U = requestAnimationFrame(() => {
		e === V && (J(), X());
	});
}
function Z({ width: e = 1920, height: t = 1080, frameRate: n = 30 } = {}) {
	P = e, F = t, M = document.createElement("canvas"), M.width = e, M.height = t, N = M.getContext("2d", { alpha: !1 }), I = new (window.AudioContext || window.webkitAudioContext)(), I.state === "suspended" && I.resume().catch(() => {}), L = I.createMediaStreamDestination();
	let r = M.captureStream(n).getVideoTracks()[0], i = L.stream.getAudioTracks()[0];
	return q = new MediaStream([r, i]), J(), q;
}
function be() {
	return q;
}
function xe(e) {
	if (console.log("video track to add: ", e), !e || e.kind !== "video") {
		console.warn("AddVideoTrack: expected a video track");
		return;
	}
	V++, Y();
	let t = z, n = document.createElement("video");
	n.muted = !0, n.playsInline = !0, n.srcObject = new MediaStream([e]), n.play().catch(() => {}), z = n, B = e, W = -1, G = -1, e.addEventListener("ended", () => {
		B === e && Q();
	}, { once: !0 }), t && (t.pause(), t.srcObject = null), X(), console.log("added video track successfully");
}
function Q() {
	V++, Y(), z && (z.pause(), z.srcObject = null), z = null, B = null, K = null, X();
}
function Se(e) {
	if (!e || e.kind !== "audio") {
		console.warn("AddAudioTrack: expected an audio track");
		return;
	}
	if (R.has(e)) return;
	let t = I.createMediaStreamSource(new MediaStream([e]));
	t.connect(L), R.set(e, { sourceNode: t }), e.addEventListener("ended", () => $(e), { once: !0 });
}
function $(e) {
	let t = R.get(e);
	t && (t.sourceNode.disconnect(), R.delete(e));
}
function Ce() {
	V++, Y(), z && (z.pause(), z.srcObject = null), z = null, B = null;
	for (let { sourceNode: e } of R.values()) e.disconnect();
	R.clear(), I?.close(), q?.getTracks().forEach((e) => e.stop()), q = null, M = null, N = null;
}
//#endregion
export { _e as AddAudio, Se as AddAudioTrack, xe as AddVideoTrack, re as CompleteRecordingSession, Ce as DisposeMixer, be as GetOutputStream, Z as InitMixer, ie as PauseRecordingSession, ve as RemoveAudio, $ as RemoveAudioTrack, Q as RemoveVideoTrack, ae as ResumeRecordingSession, ge as SetVideoTrack, oe as SetupParameters, ne as StartRecordingSession };
