export type Facing = 'environment' | 'user';
export function mediaError(error: unknown) {
  switch ((error as Error)?.name) {
    case 'NotAllowedError':
    case 'SecurityError':
      return 'Accès refusé. Dans Safari, ouvrez le menu de la page puis Réglages du site et autorisez la caméra ou le micro.';
    case 'NotFoundError':
      return 'Caméra ou microphone introuvable.';
    case 'NotReadableError':
      return 'Périphérique occupé. Fermez les autres captures puis réessayez.';
    case 'OverconstrainedError':
      return 'Cette caméra ne propose pas le mode demandé.';
    default:
      return 'Accès média indisponible. Utilisez HTTPS ou localhost et vérifiez les autorisations.';
  }
}
export function acquire(audio: boolean, video: false | MediaTrackConstraints) {
  return navigator.mediaDevices.getUserMedia({ audio, video });
}
export class MediaSession {
  private current?: MediaStream;
  get stream() {
    return (this.current ??= new MediaStream());
  }
  facing: Facing = 'user';
  private generation = 0;
  private pending = false;
  private cameras: MediaDeviceInfo[] = [];
  private enumerated = false;
  get single() {
    return this.enumerated && this.cameras.length === 1;
  }
  constructor(private interrupted: (kind: string) => void) {}
  async open(audio: boolean, facing: Facing | false) {
    if (this.pending) {
      throw new DOMException('Capture en cours', 'InvalidStateError');
    }
    const generation = this.generation;
    this.pending = true;
    try {
      const constraints: MediaTrackConstraints = {
        facingMode: { ideal: facing || 'user' },
        width: { ideal: audio || this.stream.getAudioTracks().length ? 960 : 1920 },
        frameRate: { ideal: 24, max: 30 },
      };
      if (this.nextDevice) {
        constraints.deviceId = { exact: this.nextDevice };
        this.nextDevice = undefined;
      }
      const result = await acquire(audio, facing ? constraints : false);
      if (generation !== this.generation) {
        result.getTracks().forEach((track) => track.stop());
        throw new DOMException('Annulé', 'AbortError');
      }
      for (const track of result.getTracks()) {
        this.stream.addTrack(track);
        track.onended = () => {
          this.stream.removeTrack(track);
          this.interrupted(track.kind);
        };
      }
      if (facing) {
        const actual = result.getVideoTracks()[0].getSettings().facingMode;
        this.facing = actual === 'environment' || actual === 'user' ? actual : facing;
        try {
          this.cameras = (await navigator.mediaDevices.enumerateDevices()).filter(
            (d) => d.kind === 'videoinput',
          );
          this.enumerated = true;
        } catch {
          /* Facing mode remains usable without device enumeration. */
        }
      }
      if (generation !== this.generation) {
        throw new DOMException('Annulé', 'AbortError');
      }
      return this.stream;
    } finally {
      this.pending = false;
    }
  }
  async flip() {
    const previous = this.facing;
    const current = this.stream.getVideoTracks()[0];
    const id = current?.getSettings().deviceId;
    const generation = this.generation;
    this.stopVideo();
    try {
      const stream = await this.open(false, previous === 'user' ? 'environment' : 'user');
      const track = stream.getVideoTracks()[0];
      if (id && track?.getSettings().deviceId === id) {
        this.facing = previous;
        this.stopVideo();
        const other = this.cameras.find((d) => d.deviceId !== id);
        if (!other) {
          throw new DOMException('Caméra unique', 'NotFoundError');
        }
        this.nextDevice = other.deviceId;
        await this.open(false, previous === 'user' ? 'environment' : 'user');
      }
    } catch (error) {
      if (
        generation === this.generation &&
        ['NotReadableError', 'NotFoundError', 'OverconstrainedError'].includes(
          (error as Error).name,
        )
      ) {
        await this.open(false, previous);
      }
      throw error;
    }
  }
  private nextDevice?: string;
  stopVideo() {
    for (const track of this.stream.getVideoTracks()) {
      track.stop();
      this.stream.removeTrack(track);
    }
  }
  close() {
    this.generation++;
    this.current?.getTracks().forEach((track) => track.stop());
    this.current = undefined;
  }
}
