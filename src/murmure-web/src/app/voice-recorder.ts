import { acquire } from './media-session';
import { formatAudioDuration } from './audio-duration';
import {
  Component,
  Input,
  Output,
  EventEmitter,
  OnDestroy,
  OnChanges,
  SimpleChanges,
  signal,
} from '@angular/core';

export interface VoiceDraft {
  blob: Blob;
  duration: number;
}

@Component({
  selector: 'app-voice-recorder',
  template: `
    @if (recording()) {
      <div class="voice-controls">
        <span role="status">● Enregistrement {{ formatDuration(elapsed()) }} / 5:00</span>
        <button type="button" (click)="stop()">Arrêter</button>
        <button type="button" (click)="reset()">Annuler</button>
      </div>
    }
    @if (previewUrl()) {
      <div class="voice-controls">
        <audio controls [src]="previewUrl()" aria-label="Écouter le vocal avant envoi"></audio>
        <button type="button" [disabled]="disabled" (click)="sendDraft()">Envoyer le vocal</button>
        <button type="button" [disabled]="disabled" (click)="reset()">Supprimer</button>
      </div>
    }
    @if (error()) {
      <p role="alert">{{ error() }}</p>
    }
  `,
  styles: [
    `
      :host {
        display: block;
        margin-bottom: 0;
      }
      button {
        padding: 10px;
        border-radius: 10px;
        background: #e7f0e9;
        color: #193f3a;
      }
      .voice-controls {
        margin-bottom: 10px;
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        gap: 8px;
      }
      audio {
        max-width: 100%;
        width: 280px;
      }
      p {
        color: #94432f;
      }
    `,
  ],
})
export class VoiceRecorder implements OnDestroy, OnChanges {
  @Input() conversationId = '';
  @Input() disabled = false;
  @Output() voiceReady = new EventEmitter<VoiceDraft>();
  readonly formatDuration = formatAudioDuration;

  recording = signal(false);
  starting = signal(false);
  elapsed = signal(0);
  previewUrl = signal('');
  error = signal('');
  private recorder?: MediaRecorder;
  private timer?: ReturnType<typeof setInterval>;
  private draft?: VoiceDraft;
  private generation = 0;

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['conversationId']) this.reset();
  }
  ngOnDestroy(): void {
    this.reset();
  }

  async start(): Promise<void> {
    this.reset();
    const generation = this.generation;
    this.starting.set(true);
    let stream: MediaStream | undefined;
    try {
      if (!navigator.mediaDevices?.getUserMedia || typeof MediaRecorder === 'undefined') {
        throw new Error(
          'Enregistrement indisponible. Utilisez HTTPS ou localhost et un navigateur récent.',
        );
      }
      stream = await acquire(true, false);
      if (generation !== this.generation) {
        stream.getTracks().forEach((track) => track.stop());
        return;
      }
      const mimeType = ['audio/webm;codecs=opus', 'audio/mp4', 'audio/ogg;codecs=opus'].find(
        (type) => MediaRecorder.isTypeSupported(type),
      );
      if (!mimeType) {
        throw new Error('Ce navigateur ne propose pas de format audio compatible.');
      }
      const recorder = new MediaRecorder(stream, { mimeType, audioBitsPerSecond: 64000 });
      this.recorder = recorder;
      const chunks: Blob[] = [];
      let size = 0;
      const startedAt = performance.now();
      recorder.ondataavailable = (event) => {
        if (generation !== this.generation) {
          return;
        }
        size += event.data.size;
        if (size > 6 * 1024 * 1024) {
          this.reset();
          this.error.set('Le vocal dépasse la taille maximale (6 Mo).');
          return;
        }
        chunks.push(event.data);
      };
      recorder.onerror = () => {
        if (generation !== this.generation) {
          return;
        }
        this.reset();
        this.error.set('L’enregistrement a été interrompu. Réessayez.');
      };
      recorder.onstop = async () => {
        stream!.getTracks().forEach((track) => track.stop());
        if (generation !== this.generation) {
          return;
        }
        clearInterval(this.timer);
        this.recording.set(false);
        const blob = new Blob(chunks, { type: recorder.mimeType });
        try {
          const duration = await measureAudioDuration(blob);
          if (generation !== this.generation) {
            return;
          }
          this.draft = { blob, duration };
          this.previewUrl.set(URL.createObjectURL(blob));
        } catch {
          this.error.set('Vocal vide, illisible ou supérieur à cinq minutes. Réessayez.');
        }
      };
      recorder.start(1000);
      this.recording.set(true);
      this.timer = setInterval(() => {
        const seconds = (performance.now() - startedAt) / 1000;
        this.elapsed.set(Math.floor(seconds));
        // Leave room for the final encoded audio frame, while enforcing 300 seconds below.
        if (seconds >= 299) {
          this.stop();
        }
      }, 200);
    } catch (error) {
      stream?.getTracks().forEach((track) => track.stop());
      this.error.set(
        error instanceof DOMException
          ? 'Microphone inaccessible : vérifiez son autorisation dans le navigateur.'
          : (error as Error).message,
      );
    } finally {
      this.starting.set(false);
    }
  }

  stop(): void {
    if (this.recorder?.state === 'recording') {
      this.recorder.stop();
    }
    clearInterval(this.timer);
  }
  sendDraft(): void {
    if (this.draft) {
      this.voiceReady.emit(this.draft);
    }
  }
  reset(): void {
    this.generation++;
    this.stop();
    this.recorder?.stream.getTracks().forEach((track) => track.stop());
    this.recorder = undefined;
    this.recording.set(false);
    this.elapsed.set(0);
    if (this.previewUrl()) {
      URL.revokeObjectURL(this.previewUrl());
    }
    this.previewUrl.set('');
    this.draft = undefined;
    this.error.set('');
  }
}

export async function measureAudioDuration(blob: Blob): Promise<number> {
  if (!blob.size || blob.size > 6 * 1024 * 1024) throw new Error('Taille audio invalide.');
  const context = new AudioContext();
  try {
    const audio = await context.decodeAudioData(await blob.arrayBuffer());
    if (!Number.isFinite(audio.duration) || audio.duration <= 0 || audio.duration > 300)
      throw new Error('Durée audio invalide.');
    return audio.duration;
  } finally {
    await context.close();
  }
}
