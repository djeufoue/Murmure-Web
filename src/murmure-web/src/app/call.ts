import {
  Component,
  ElementRef,
  HostListener,
  OnDestroy,
  ViewChild,
  signal,
  input,
  output,
} from '@angular/core';
import { HubConnection } from '@microsoft/signalr';
import { Conversation, Me } from './models';
import { MediaSession, mediaError } from './media-session';
import { verifyContactKey } from './vault';
import { encryptAndSignPayload, decryptAndVerifyPayload } from './crypto-core.mjs';

interface Signal {
  id: string;
  conversationId: string;
  video: boolean;
  action: string;
  data?: string;
}
interface Response {
  result: string;
  settings?: RTCConfiguration;
}
const states: Record<string, string> = {
  incoming: 'Appel entrant',
  outgoing: 'Sonnerie…',
  connecting: 'Connexion…',
  connected: 'En ligne',
  reconnecting: 'Reconnexion…',
  missed: 'Appel manqué',
  unanswered: 'Sans réponse',
  busy: 'Correspondant occupé',
  reject: 'Appel refusé',
  cancel: 'Appel annulé',
  ended: 'Appel terminé',
  taken: 'Traité sur un autre appareil',
  failed: 'Connexion impossible',
  limited: 'Trop de tentatives. Réessayez plus tard.',
  expired: 'Invitation expirée',
};
class Session {
  peer?: RTCPeerConnection;
  settings?: RTCConfiguration;
  media: MediaSession;
  sender?: RTCRtpSender;
  early: Signal[] = [];
  candidates: RTCIceCandidateInit[] = [];
  sending: RTCIceCandidateInit[] = [];
  published = false;
  round = 0;
  incoming = Promise.resolve();
  outgoing = Promise.resolve();
  started = 0;
  lastAudio = 0;
  lastBytes = 0;

  tuned = false;
  active = false;
  constructor(
    readonly signal: Signal,
    readonly contact: Conversation,
    readonly caller: boolean,
    interrupted: (kind: string) => void,
  ) {
    this.media = new MediaSession(interrupted);
  }
}

@Component({
  selector: 'app-call',
  templateUrl: './call.html',
  styleUrl: './call.css',
})
export class CallComponent implements OnDestroy {
  @ViewChild('panel') panel!: ElementRef<HTMLDialogElement>;
  @ViewChild('sound') sound!: ElementRef<HTMLAudioElement>;
  readonly interruption = signal('');
  @ViewChild('remote') remote!: ElementRef<HTMLVideoElement>;
  @ViewChild('local') local!: ElementRef<HTMLVideoElement>;
  readonly contacts = input.required<Conversation[]>();
  readonly owner = input.required<Me | null>();
  readonly incoming = output<void>();
  readonly key = input.required<string>();
  readonly occupied = input(false);
  readonly status = signal('');
  readonly active = signal<Session | null>(null);
  readonly muted = signal(false);
  readonly camera = signal(false);
  readonly remoteVideo = signal(false);
  readonly mirrored = signal(true);
  readonly switching = signal(false);
  readonly single = signal(false);
  readonly duration = signal('');
  readonly playback = signal(false);
  readonly hint = signal('');
  readonly labels = states;
  private hub?: HubConnection;
  private timeout?: ReturnType<typeof setTimeout>;
  private interval?: ReturnType<typeof setInterval>;
  private ringing?: ReturnType<typeof setInterval>;
  private tone?: AudioContext;
  private dismissed = new Set<string>();

  bind(hub: HubConnection) {
    this.hub = hub;
    hub.on('Call', (signal: Signal) => this.receive(signal));
    const lost = () => {
      if (this.hub === hub && this.active()) {
        this.finish('failed');
      }
    };
    hub.onclose(lost);
    hub.onreconnecting(lost);
    hub.onreconnected(() => this.pending());
  }
  async pending() {
    const item = await this.hub?.invoke<Signal | null>('PendingCall').catch(() => null);
    if (item) {
      this.receive(item);
    }
    return item;
  }
  private show(signal: Signal, contact: Conversation, caller: boolean) {
    const session = new Session(signal, contact, caller, (kind) => {
      if (this.active() !== session) {
        return;
      }
      if (kind === 'audio') {
        this.leave('failed');
        return;
      }
      this.camera.set(false);
      this.hint.set('Caméra interrompue. Réactivez-la pour réessayer.');
      void this.send(session, 'camera', 'off').catch(() => this.fail(session));
    });
    this.active.set(session);
    this.status.set(caller ? 'outgoing' : 'incoming');
    this.duration.set('');
    this.hint.set('');
    this.camera.set(false);
    this.muted.set(false);
    this.playback.set(false);
    this.remoteVideo.set(false);
    this.switching.set(false);
    this.panel.nativeElement.showModal();
    this.deadline(session, 45000);
    try {
      this.tone = new AudioContext();
      const ring = () => {
        const ctx = this.tone;
        if (!ctx || ctx.state !== 'running') {
          return;
        }
        const oscillator = ctx.createOscillator(),
          gain = ctx.createGain();
        oscillator.frequency.value = caller ? 425 : 660;
        gain.gain.value = 0.055;
        gain.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + 0.8);
        oscillator.connect(gain).connect(ctx.destination);
        oscillator.start();
        oscillator.stop(ctx.currentTime + 0.8);
      };
      ring();
      this.ringing = setInterval(ring, 2200);
    } catch {
      /* Visual invitation remains available. */
    }
    return session;
  }
  private silence() {
    clearInterval(this.ringing);
    void this.tone?.close().catch(() => {});
    this.tone = undefined;
  }
  private deadline(s: Session, ms: number) {
    clearTimeout(this.timeout);
    this.timeout = setTimeout(() => {
      if (this.active() === s) {
        this.leave(
          s.active ? 'failed' : 'missed',
          s.active ? 'Le flux audio ne passe pas. Vérifiez le réseau et réessayez.' : '',
        );
      }
    }, ms);
  }
  private async send(s: Session, action: string, data?: string) {
    if (!this.hub) {
      throw new Error();
    }
    const result = await this.hub.invoke<Response>('SignalCall', { ...s.signal, action, data });
    if (result.result !== 'ok') {
      if (this.active() === s) {
        if (s.active && ['offer', 'answer', 'ice', 'camera'].includes(action)) {
          void this.hub.invoke('SignalCall', { ...s.signal, action: 'hangup' }).catch(() => {});
        }
        this.finish(states[result.result] ? result.result : 'failed');
      }
      throw new Error();
    }
    return result.settings;
  }
  async start(contact: Conversation, video: boolean) {
    if (
      this.active() ||
      this.occupied() ||
      contact.status !== 'Accepted' ||
      contact.changedFingerprint
    ) {
      return;
    }
    const s = this.show(
      { id: crypto.randomUUID(), conversationId: contact.id, video, action: 'invite' },
      contact,
      true,
    );
    try {
      await this.check(s);
      s.settings = await this.send(s, 'invite');
    } catch {
      this.fail(s);
    }
  }
  private async check(s: Session) {
    await verifyContactKey(this.owner()!.id, s.contact.peer.id, s.contact.peer.publicKey);
    if (this.active() !== s) {
      throw new Error();
    }
  }
  async accept() {
    const s = this.active();
    if (!s || this.status() !== 'incoming' || this.occupied()) {
      return;
    }
    this.status.set('connecting');
    this.silence();
    try {
      await this.check(s);
      s.active = true;
      s.settings = await this.send(s, 'accept');
      if (this.active() === s) {
        await this.connect(s);
      }
    } catch {
      this.fail(s);
    }
  }
  private receive(event: Signal) {
    const s = this.active();
    if (event.action === 'invite') {
      if (s || this.dismissed.has(event.id)) {
        return;
      }
      const contact = this.contacts().find((c) => c.id === event.conversationId);
      if (contact?.status === 'Accepted' && !contact.changedFingerprint) {
        this.incoming.emit();
        this.show(event, contact, false);
      }
      return;
    }
    if (!s || event.id !== s.signal.id || event.conversationId !== s.contact.id) {
      return;
    }
    if (['ended', 'cancel', 'reject', 'missed', 'taken', 'hangup'].includes(event.action)) {
      const result = event.action === 'hangup' ? 'ended' : event.action;
      this.finish(
        result === 'cancel' && !s.caller
          ? 'missed'
          : result === 'missed' && s.caller
            ? 'unanswered'
            : result,
      );
      return;
    }
    if (event.action === 'accept' && s.caller && !s.active) {
      s.active = true;
      void this.connect(s).catch(() => this.fail(s));
    } else if (event.action === 'camera') {
      this.remoteVideo.set(event.data === 'on');
    } else if (s.active && ['offer', 'answer', 'ice'].includes(event.action)) {
      s.incoming = s.incoming.then(() => this.process(s, event)).catch(() => this.fail(s));
    }
  }
  private async connect(s: Session) {
    this.silence();
    this.status.set('connecting');
    this.deadline(s, 35000);
    const stream = await s.media.open(true, s.signal.video ? 'user' : false).catch((error) => {
      if (this.active() === s) {
        this.leave('failed', mediaError(error));
      }
      throw error;
    });
    if (this.active() !== s) {
      return;
    }
    if (!s.settings) {
      throw new Error();
    }
    const pc = (s.peer = new RTCPeerConnection(s.settings));
    for (const track of stream.getTracks()) {
      const sender = pc.addTrack(track, stream);
      if (track.kind === 'video') {
        s.sender = sender;
      }
    }
    this.preview(s);
    const remote = this.remote.nativeElement;
    // A suspended inline video must not pause the audio renderer.
    remote.muted = true;
    const sound = this.sound.nativeElement;
    this.watchInterruptions(s);
    pc.ontrack = ({ track }) => {
      if (this.active() !== s) {
        return;
      }
      if (track.kind === 'video') {
        remote.srcObject = new MediaStream([track]);
        this.remoteVideo.set(true);
        void remote.play().catch(() => {});
      } else {
        sound.srcObject = new MediaStream([track]);
        void this.play();
      }
    };
    pc.onicecandidate = ({ candidate }) => {
      if (!candidate?.candidate || this.active() !== s) {
        return;
      }
      if (!s.published) {
        s.sending.push(candidate.toJSON());
      } else {
        this.publish(s, 'ice', candidate.toJSON());
      }
    };
    pc.onconnectionstatechange = () => {
      if (this.active() !== s) {
        return;
      }
      if (['failed', 'disconnected'].includes(pc.connectionState)) {
        this.reconnect(s);
      }
    };
    pc.oniceconnectionstatechange = () => {
      if (this.active() === s && pc.iceConnectionState === 'failed') {
        this.reconnect(s);
      }
    };
    this.interval = setInterval(() => void this.measure(s).catch(() => this.fail(s)), 1000);
    if (s.caller) {
      await this.offer(s, false);
    } else {
      for (const event of s.early.splice(0)) {
        this.receive(event);
      }
    }
  }
  private async offer(s: Session, restart: boolean) {
    const pc = s.peer!;
    s.round++;
    s.published = false;
    await pc.setLocalDescription(await pc.createOffer({ iceRestart: restart }));
    this.describe(s, 'offer');
  }
  private describe(s: Session, action: string) {
    this.publish(s, action, s.peer!.localDescription!.toJSON());
    s.published = true;
    for (const candidate of s.sending.splice(0)) {
      this.publish(s, 'ice', candidate);
    }
  }
  private publish(s: Session, action: string, value: unknown) {
    const round = s.round;
    s.outgoing = s.outgoing
      .then(async () => {
        if (this.active() !== s) {
          return;
        }
        const data = await encryptAndSignPayload(
          {
            kind: 'murmure-call-v1',
            id: s.signal.id,
            conversationId: s.contact.id,
            video: s.signal.video,
            round,
            action,
            value,
          },
          this.key(),
          [s.contact.peer.publicKey],
        );
        if (this.active() === s) {
          await this.send(s, action, data);
        }
      })
      .catch(() => this.fail(s));
  }
  private async process(s: Session, event: Signal) {
    if (this.active() !== s) {
      return;
    }
    const pc = s.peer;
    if (!pc) {
      s.early.push(event);
      return;
    }
    const payload = await decryptAndVerifyPayload(event.data, this.key(), s.contact.peer.publicKey);
    if (this.active() !== s) {
      return;
    }
    if (
      payload.kind !== 'murmure-call-v1' ||
      payload.id !== s.signal.id ||
      payload.video !== s.signal.video ||
      payload.conversationId !== s.contact.id ||
      payload.action !== event.action
    ) {
      throw new Error();
    }
    if (event.action === 'ice') {
      if (payload.round < s.round) {
        return;
      }
      if (
        !pc.remoteDescription ||
        payload.round > s.round ||
        pc.signalingState === 'have-local-offer'
      ) {
        s.candidates.push(payload.value);
      } else {
        await pc.addIceCandidate(payload.value);
      }
      return;
    }
    if (
      payload.value.type !== event.action ||
      payload.round !== (event.action === 'offer' ? s.round + 1 : s.round)
    ) {
      throw new Error();
    }
    s.round = payload.round;
    if (event.action === 'offer') {
      s.published = false;
    }
    await pc.setRemoteDescription(payload.value);
    for (const item of s.candidates.splice(0)) {
      await pc.addIceCandidate(item);
    }
    if (event.action === 'offer') {
      await pc.setLocalDescription(await pc.createAnswer());
      this.describe(s, 'answer');
    }
  }

  private async measure(s: Session) {
    const pc = s.peer!;
    const stats = await pc.getStats();
    if (this.active() !== s) {
      return;
    }
    let bytes = 0;
    stats.forEach((item) => {
      if (item.type === 'inbound-rtp' && item.kind === 'audio') {
        bytes += item.bytesReceived;
      }
    });
    const now = performance.now();
    if (
      bytes > s.lastBytes &&
      (pc.connectionState === 'connected' ||
        ['connected', 'completed'].includes(pc.iceConnectionState))
    ) {
      s.lastAudio = now;
      if (this.status() !== 'connected') {
        this.status.set('connected');
        clearTimeout(this.timeout);
        if (!s.started) {
          s.started = now;
          // The server timestamps the first confirmed inbound media, independently of ringing.
          void this.hub?.invoke('SignalCall', { ...s.signal, action: 'connected' }).catch(() => {});
        }
      }
    }
    s.lastBytes = bytes;
    if (s.sender && s.started && !s.tuned) {
      s.tuned = true;
      const params = s.sender.getParameters();
      if (params.encodings?.length) {
        params.encodings[0].maxBitrate = 1100000;
        params.encodings[0].maxFramerate = 24;
        void s.sender.setParameters(params).catch(() => {});
      }
    }
    if (s.started) {
      const elapsed = Math.floor((now - s.started) / 1000);
      this.duration.set(Math.floor(elapsed / 60) + ':' + String(elapsed % 60).padStart(2, '0'));
      if (now - s.lastAudio > 6000) {
        this.reconnect(s);
      }
    }
  }
  private reconnect(s: Session) {
    if (this.status() === 'reconnecting') {
      return;
    }
    this.status.set('reconnecting');
    this.deadline(s, 18000);
    if (s.caller && s.peer?.signalingState === 'stable' && s.round < 5) {
      void this.offer(s, true).catch(() => this.fail(s));
    }
  }
  private watchInterruptions(s: Session) {
    const update = () => {
      if (this.active() !== s) {
        return;
      }
      const [audio] = s.media.stream.getAudioTracks();
      const [video] = s.media.stream.getVideoTracks();
      this.interruption.set(
        audio?.muted
          ? 'Micro suspendu par le système. Revenez dans Murmure ou fermez l’autre application audio.'
          : video?.muted
            ? 'Caméra suspendue par le système. L’appel reste ouvert.'
            : '',
      );
    };
    for (const track of s.media.stream.getTracks()) {
      track.onmute = update;
      track.onunmute = update;
    }
    update();
  }
  @HostListener('document:visibilitychange')
  @HostListener('window:pageshow')
  resumeCall() {
    const s = this.active();
    if (document.hidden || !s?.peer) {
      return;
    }
    this.watchInterruptions(s);
    if (this.sound.nativeElement.srcObject) {
      void this.play();
    }
    const local = this.local.nativeElement;
    if (this.camera() && local.paused) {
      void local.play().catch(() => {});
    }
    void this.measure(s).catch(() => {});
  }
  async play() {
    const s = this.active();
    try {
      const remote = this.remote.nativeElement;
      if (remote.srcObject && remote.paused) {
        void remote.play().catch(() => {});
      }
      await this.sound.nativeElement.play();
      if (s === this.active()) {
        this.playback.set(false);
      }
    } catch {
      if (s === this.active()) {
        this.playback.set(true);
      }
    }
  }
  private preview(s: Session) {
    this.local.nativeElement.muted = true;
    this.local.nativeElement.srcObject = s.media.stream;
    this.camera.set(!!s.media.stream.getVideoTracks().length);
    this.mirrored.set(s.media.facing === 'user');
    this.single.set(s.media.single);
  }
  mute() {
    const track = this.active()?.media.stream.getAudioTracks()[0];
    if (track) {
      track.enabled = !track.enabled;
      this.muted.set(!track.enabled);
    }
  }
  async video(flip = false) {
    const s = this.active();
    if (!s?.sender || this.switching()) {
      return;
    }
    this.switching.set(true);
    this.hint.set('');
    try {
      if (flip) {
        await s.media.flip();
      } else if (this.camera()) {
        s.media.stopVideo();
      } else {
        await s.media.open(false, s.media.facing);
      }
    } catch (error) {
      if (this.active() === s) {
        this.hint.set(mediaError(error));
      }
    }
    if (this.active() !== s) {
      return;
    }
    try {
      await s.sender.replaceTrack(s.media.stream.getVideoTracks()[0] ?? null);
      this.preview(s);
      this.watchInterruptions(s);
      await this.send(s, 'camera', this.camera() ? 'on' : 'off');
    } catch {
      this.fail(s);
    } finally {
      if (this.active() === s) {
        this.switching.set(false);
      }
    }
  }
  private fail(s: Session) {
    if (this.active() === s) {
      this.leave('failed');
    }
  }
  @HostListener('window:pagehide')
  depart() {
    if (this.status() === 'incoming') {
      this.finish('taken');
    } else {
      this.leave();
    }
  }
  ngOnDestroy() {
    this.depart();
  }
  leave(state = 'ended', hint = '') {
    const s = this.active();
    if (!s) {
      return;
    }
    void this.send(s, s.active ? 'hangup' : s.caller ? 'cancel' : 'reject').catch(() => {});
    this.finish(state, hint);
  }
  private finish(state: string, hint = '') {
    const s = this.active();
    if (!s) {
      return;
    }
    this.active.set(null);
    this.dismissed.add(s.signal.id);
    if (this.dismissed.size > 64) {
      this.dismissed.delete(this.dismissed.values().next().value!);
    }
    this.silence();
    clearInterval(this.interval);
    clearTimeout(this.timeout);
    s.peer?.close();
    s.media.close();
    this.sound.nativeElement.srcObject = null;
    this.interruption.set('');
    this.remote.nativeElement.srcObject = null;
    this.local.nativeElement.srcObject = null;
    this.panel.nativeElement.close();
    this.status.set(state);
    this.hint.set(hint);
    this.timeout = setTimeout(() => this.status.set(''), 6000);
  }
}
