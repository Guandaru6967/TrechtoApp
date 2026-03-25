//#region Pages/JS/MeetingSession/MeetingFunctions.js
var e = null, t = null, n = null, r = null, i = /* @__PURE__ */ new Map(), a = /* @__PURE__ */ new Map(), o = null;
function s(t) {
	e = t;
}
function c(e) {}
function l() {}
async function u(e = !0, t = !0) {
	return await navigator.mediaDevices.getUserMedia({
		video: t === !1 ? !1 : {
			width: 1280,
			height: 720,
			frameRate: 30
		},
		audio: e
	});
}
async function d() {
	return await navigator.mediaDevices.getDisplayMedia({
		video: {
			width: 1920,
			height: 720
		},
		audio: !0
	});
}
async function f(e, t) {
	return null;
}
function p(e, t) {
	t.srcObject = new MediaStream([e]), t.autoplay = !0;
}
function m(e) {
	let t = document.createElement("audio");
	t.srcObject = new MediaStream([e]), t.autoplay = !0, document.body.appendChild(t);
}
function h(e, t, n) {
	e && (t && (t.srcObject = null), n && (n.srcObject = null), e.close());
}
async function g(t) {
	if (!t) return;
	let n = t.track;
	t.close(), n && n.stop(), await e?.invokeMethodAsync("NotifyServerProducerStopped", t.id);
}
function _(e) {}
function v(e) {
	o = e;
}
async function y() {
	t = new mediasoupClient.Device();
}
async function b(e) {
	if (!t) throw Error("Device not created");
	let n = JSON.parse(e);
	await t.load({ rtpCapabilities: n });
}
function x() {
	return t ? JSON.stringify(t.rtpCapabilities) : null;
}
async function S(e) {
	if (!t) throw Error("Device not loaded");
	let r = JSON.parse(e);
	return n = t.createSendTransport(r), n.on("connect", async ({ dtlsParameters: e }, t, n) => {
		try {
			await o.invoke("ForwardDTLSParams", !1, JSON.stringify(e)), t();
		} catch (e) {
			n(e);
		}
	}), n.on("produce", async ({ kind: e, rtpParameters: t, appData: r }, i, a) => {
		try {
			i({ id: await o.invoke("Produce", {
				transportId: n.id,
				kind: e,
				rtpParameters: t,
				appData: r
			}) });
		} catch (e) {
			a(e);
		}
	}), n.id;
}
async function C(e) {
	if (!t) throw Error("Device not loaded");
	let n = JSON.parse(e);
	return r = t.createRecvTransport(n), r.on("connect", async ({ dtlsParameters: e }, t, n) => {
		try {
			await o.invoke("ForwardDTLSParams", !0, JSON.stringify(e)), t();
		} catch (e) {
			console.log("error connecting recv transport ... ", e), n(e);
		}
	}), r.id;
}
async function w(e) {
	if (!n) throw Error("SendTransport not created");
	let t = await n.produce({
		track: e,
		appData: { mediaTag: "audio" }
	});
	return i.set(t.id, t), t.id;
}
async function T(e) {
	if (!n) throw Error("SendTransport not created");
	let t = await n.produce({
		track: e,
		encodings: [
			{ maxBitrate: 1e5 },
			{ maxBitrate: 3e5 },
			{ maxBitrate: 9e5 }
		],
		appData: { mediaTag: "video" }
	});
	return i.set(t.id, t), t.id;
}
function E(e) {
	let t = i.get(e);
	t && (t.close(), i.delete(e));
}
async function D(e) {
	if (!r) throw Error("RecvTransport not created");
	let t = JSON.parse(e), n = await r.consume({
		id: t.id,
		producerId: t.producerId,
		kind: t.kind,
		rtpParameters: t.rtpParameters
	});
	return a.set(n.id, n), {
		consumerId: n.id,
		kind: n.kind,
		track: n.track
	};
}
function O(e) {
	return o.invoke("ResumeConsumer", { consumerId: e });
}
function k(e) {
	let t = a.get(e);
	t && (t.close(), a.delete(e));
}
function A() {
	return n?.id || null;
}
function j() {
	return r?.id || null;
}
function M() {
	return t !== null && t.loaded;
}
//#endregion
export { m as AttachAudioTrack, p as AttachVideoTrack, k as CloseConsumer, E as CloseProducer, f as CombineStreams, D as CreateConsumer, y as CreateDevice, C as CreateRecvTransport, S as CreateSendTransport, M as GetDeviceLoaded, j as GetRecvTransportId, x as GetRtpCapabilities, A as GetSendTransportId, s as InitializePageReference, b as LoadDeviceRtpCapabilities, _ as LoadMeetingRoom, v as LoadMeetingRoomService, w as ProduceAudio, T as ProduceVideo, c as RecordingUploadFunction, O as ResumeConsumer, l as StartRecording, d as StartScreenShare, u as StartUserMedia, h as StopConsumerObject, g as StopProducerObject };
