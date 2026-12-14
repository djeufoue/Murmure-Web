import { formatAudioDuration } from './audio-duration';
import {
  Component,
  Input,
  Output,
  EventEmitter,
  ViewChild,
  ElementRef,
  OnChanges,
  SimpleChanges,
  OnDestroy,
  signal,
} from '@angular/core';

@Component({
  selector: 'app-voice-player',
  template: `
    <div class="voice" [class.listened]="listened">
      <button
        type="button"
        [disabled]="disabled"
        [attr.title]="error() || null"
        [attr.aria-label]="playing() ? 'Mettre en pause' : 'Écouter le vocal'"
        (click)="toggle()"
      >
        {{ playing() ? 'Ⅱ' : '▶' }}
      </button>
      <div class="track">
        <div class="wave" aria-hidden="true">
          @for (height of waveform(); track $index) {
            <span [class.passed]="$index / 36 < progress()" [style.height.px]="height"></span>
          }
        </div>
        <input
          type="range"
          min="0"
          [max]="duration"
          step="0.1"
          [value]="position()"
          [disabled]="!source"
          aria-label="Position dans le vocal"
          (input)="seek($event)"
        />
        <small>{{ time(position() || duration) }}</small>
      </div>
      <span class="avatar" aria-hidden="true">🎙</span>
      <audio
        #media
        class="voice-player"
        [attr.src]="source || null"
        preload="metadata"
        (playing)="onPlaying()"
        (pause)="playing.set(false)"
        (ended)="playing.set(false); finished.emit()"
        (timeupdate)="position.set(media.currentTime)"
        (error)="onPlaybackError()"
      ></audio>
    </div>
  `,
  styles: [
    `
      :host {
        display: block;
        max-width: 100%;
        width: 280px;
      }
      .voice {
        display: flex;
        align-items: center;
        gap: 10px;
        color: #6f8a79;
      }
      .voice.listened {
        color: #0879b4;
      }
      button {
        background: transparent;
        color: inherit;
        font-size: 21px;
        min-width: 36px;
        min-height: 44px;
      }
      .track {
        position: relative;
        flex: 1;
        min-width: 0;
      }
      .wave {
        height: 32px;
        display: flex;
        align-items: center;
        gap: 2px;
      }
      .wave span {
        flex: 1;
        background: currentColor;
        opacity: 0.45;
        border-radius: 3px;
      }
      .wave .passed {
        opacity: 1;
      }
      input {
        position: absolute;
        top: 0;
        left: 0;
        width: 100%;
        height: 32px;
        margin: 0;
        padding: 0;
        opacity: 0.01;
        cursor: pointer;
      }
      input:focus-visible {
        opacity: 0.6;
      }
      small {
        font-size: 11px;
        font-variant-numeric: tabular-nums;
      }
      .avatar {
        width: 34px;
        height: 34px;
        border-radius: 50%;
        display: grid;
        place-items: center;
        background: #193f3a10;
      }
      audio {
        display: none;
      }
    `,
  ],
})
export class VoicePlayer implements OnChanges, OnDestroy {
  @Input() messageId = '';
  @Input() source = '';
  @Input() duration = 0;
  @Input() listened = false;
  @Input() disabled = false;
  @Output() load = new EventEmitter<void>();
  @Output() started = new EventEmitter<void>();
  @Output() finished = new EventEmitter<void>();
  @ViewChild('media') media?: ElementRef<HTMLAudioElement>;
  playing = signal(false);
  position = signal(0);
  error = signal('');
  waveform = signal(Array(36).fill(8));
  private pendingPlay = false;
  private generation = 0;
  progress(): number {
    return this.duration ? this.position() / this.duration : 0;
  }
  time(value: number): string {
    return formatAudioDuration(value, true);
  }
  pause(): void {
    this.pendingPlay = false;
    this.media?.nativeElement.pause();
    this.playing.set(false);
  }

  toggle(): void {
    if (this.playing()) {
      this.pause();
      return;
    }

    this.play();
  }

  play(): void {
    if (this.disabled) return;
    this.error.set('');
    if (!this.source) {
      this.pendingPlay = true;
      this.load.emit();
      return;
    }
    const audio = this.media!.nativeElement;
    if (audio.paused) {
      void audio.play().catch(() => this.error.set('Appuyez à nouveau pour écouter.'));
    } else {
      audio.pause();
    }
  }
  seek(event: Event): void {
    if (this.media && this.source)
      this.media.nativeElement.currentTime = Number((event.target as HTMLInputElement).value);
  }
  onPlaybackError(): void {
    if (!this.source) {
      return;
    }

    this.playing.set(false);
    this.error.set('Réessayer la lecture');
  }

  onPlaying(): void {
    this.error.set('');
    this.playing.set(true);
    this.started.emit();
  }
  ngOnChanges(changes: SimpleChanges): void {
    if (!changes['source'] || !this.source) {
      return;
    }
    void this.updateWaveform();
    if (this.pendingPlay) {
      this.pendingPlay = false;
      requestAnimationFrame(
        () =>
          void this.media?.nativeElement
            .play()
            .catch(() => this.error.set('Appuyez pour écouter.')),
      );
    }
  }
  async updateWaveform(): Promise<void> {
    const generation = ++this.generation;
    const context = new AudioContext();
    try {
      const audio = await context.decodeAudioData(await (await fetch(this.source)).arrayBuffer());
      const data = audio.getChannelData(0);
      const peaks = Array.from({ length: 36 }, (_, index) => {
        const start = Math.floor((index * data.length) / 36);
        const end = Math.floor(((index + 1) * data.length) / 36);
        let peak = 0;
        for (let offset = start; offset < end; offset++)
          peak = Math.max(peak, Math.abs(data[offset]));
        return peak;
      });
      const maximum = Math.max(0.01, ...peaks);
      if (generation === this.generation)
        this.waveform.set(peaks.map((peak) => 4 + (26 * peak) / maximum));
    } catch {
      /* The audio element reports playback failures. */
    } finally {
      await context.close();
    }
  }
  ngOnDestroy(): void {
    this.generation++;
    this.media?.nativeElement.pause();
  }
}
