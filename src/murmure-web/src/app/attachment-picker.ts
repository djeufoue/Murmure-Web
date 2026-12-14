import { MediaSession, mediaError } from './media-session';
import {
  Component,
  ElementRef,
  EventEmitter,
  HostListener,
  inject,
  Input,
  OnDestroy,
  Output,
  signal,
  ViewChild,
} from '@angular/core';
import { prepareDocument, preparePhoto, PreparedFile } from './attachments';

@Component({
  selector: 'app-attachment-picker',
  template: ` <button
      type="button"
      class="plus"
      [disabled]="disabled || processing()"
      aria-label="Ajouter une pièce jointe"
      [attr.aria-expanded]="open()"
      (click)="open.set(!open())"
    >
      {{ processing() ? '…' : open() ? '×' : '+' }}
    </button>
    <input
      hidden
      #documentInput
      type="file"
      accept=".pdf,.txt,.docx,.xlsx,.pptx"
      (change)="choose(documentInput, false)"
    />
    <input
      hidden
      #photoInput
      type="file"
      accept="image/jpeg,image/png,image/webp,image/avif,image/heic,image/heif"
      (change)="choose(photoInput, true)"
    />
    @if (open()) {
      <div class="choices" role="group" aria-label="Pièce jointe">
        <button type="button" (click)="open.set(false); documentInput.click()">
          <svg viewBox="0 0 24 24" aria-hidden="true">
            <path fill="#ac94ff" d="M5 2h9l5 5v15H5z" />
            <path
              fill="none"
              stroke="#25242b"
              stroke-width="1.6"
              d="M13 2v6h6M8 12h8m-8 4h6"
            /></svg
          >Document
        </button>
        <button type="button" (click)="open.set(false); photoInput.click()">
          <svg viewBox="0 0 24 24" aria-hidden="true">
            <rect x="3" y="4" width="19" height="16" rx="3" fill="#51b6ff" />
            <circle cx="9" cy="9" r="2" fill="#20262b" />
            <path fill="#20262b" d="m5 18 5-5 2 2 4-5 4 8z" /></svg
          >Photos
        </button>
        <button type="button" (click)="camera()">
          <svg viewBox="0 0 24 24" aria-hidden="true">
            <path fill="#ff638f" d="M2 6h5l2-3h6l2 3h5v14H2z" />
            <circle cx="12" cy="13" r="4" fill="#242126" /></svg
          >Caméra
        </button>
      </div>
    }
    <input
      type="file"
      hidden
      #native
      accept="image/*"
      capture="environment"
      (change)="choose(native, true)"
    />
    <dialog #cameraDialog (cancel)="stopCamera()" aria-label="Prendre une photo">
      <video
        #preview
        autoplay
        muted
        playsinline
        [hidden]="review() || (error() && !ready())"
      ></video>
      @if (review()) {
        <img [src]="review()" alt="Photo complète avant envoi" />
      }
      <button class="close" type="button" aria-label="Annuler" (click)="stopCamera()">×</button>
      @if (error()) {
        <p role="alert">{{ error() }}</p>
      }
      <div class="controls">
        @if (review()) {
          <button type="button" (click)="start()">Reprendre</button>
          <button type="button" class="use" (click)="usePhoto()">Utiliser la photo</button>
        } @else if (error() && !ready()) {
          <button type="button" (click)="start()">Réessayer</button>
          <button type="button" (click)="stopCamera(); native.click()">Caméra du téléphone</button>
        } @else {
          <small>Photo entière à l’aperçu</small>
          <button
            type="button"
            class="shutter"
            aria-label="Prendre la photo"
            [disabled]="!ready() || switching()"
            (click)="capture()"
          ></button>
          <button
            type="button"
            class="flip"
            [disabled]="!ready() || switching() || single()"
            (click)="start(true)"
            [attr.aria-label]="single() ? 'Une seule caméra disponible' : 'Changer de caméra'"
          >
            <svg
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              stroke-width="1.7"
              aria-hidden="true"
            >
              <path
                d="M2 9V6h5l2-3h6l2 3h5v4M22 15v5H2v-6M7 13a5 5 0 0 1 9-3l1 2m0-4v4h-4m4 2a5 5 0 0 1-9 2l-1-2m0 4v-4h4"
              />
            </svg>
            @if (single()) {
              <small>Caméra unique</small>
            }
          </button>
        }
      </div>
    </dialog>`,
  styles: `
    :host {
      position: relative;
      flex: none;
    }
    button {
      background: none;
      color: inherit;
    }
    .plus {
      font-size: 28px;
      line-height: 34px;
      width: 32px;
      padding: 0;
      color: var(--green);
    }
    .choices {
      position: absolute;
      bottom: calc(100% + 18px);
      left: -12px;
      z-index: 10;
      width: 195px;
      background: #202325;
      border-radius: 17px;
      padding: 7px;
      border: 1px solid #393b3c;
      color: white;
      box-shadow: 0 10px 28px #0003;
    }
    .choices button {
      display: flex;
      align-items: center;
      gap: 13px;
      border-radius: 11px;
      width: 100%;
      padding: 11px;
      font-size: 15px;
    }
    .choices button:hover,
    .choices button:focus-visible {
      background: #ffffff16;
    }
    svg {
      width: 23px;
      height: 23px;
    }
    dialog {
      background: #101c19;
      color: white;
      border: none;
      border-radius: 18px;
      padding: 0;
      width: min(92vw, 560px);
      height: 75vh;
      overflow: hidden;
    }
    dialog::backdrop {
      background: #07100ee0;
    }
    video,
    img {
      width: 100%;
      height: 100%;
      object-fit: contain;
    }
    dialog button {
      border-radius: 30px;
      padding: 12px;
      min-width: 46px;
      background: #10241fc4;
    }
    .close {
      position: absolute;
      top: max(12px, env(safe-area-inset-top));
      left: max(12px, env(safe-area-inset-left));
      font-size: 25px;
      line-height: 24px;
    }
    .controls {
      position: absolute;
      inset: auto 0 0;
      display: flex;
      justify-content: space-evenly;
      align-items: center;
      gap: 8px;
      padding: 20px max(10px, env(safe-area-inset-right)) max(14px, env(safe-area-inset-bottom))
        max(10px, env(safe-area-inset-left));
      background: linear-gradient(transparent, #061714dc);
    }
    .shutter {
      border: 4px solid white;
      background: white;
      box-shadow: inset 0 0 0 4px #142d26;
      width: 72px;
      height: 72px;
      flex: none;
    }
    .flip,
    .controls > small {
      width: 88px;
      text-align: center;
    }
    .flip small {
      display: block;
      font-size: 10px;
    }
    .use {
      background: var(--mint);
      color: var(--ink);
    }
    p {
      position: absolute;
      top: 38%;
      inset-inline: 12px;
      background: #122b27;
      padding: 14px;
      border-radius: 14px;
      text-align: center;
    }
    @media (pointer: coarse), (any-pointer: coarse) and (max-width: 1366px), (max-width: 700px) {
      dialog {
        position: fixed;
        inset: 0;
        margin: 0;
        width: 100%;
        max-width: none;
        height: 100vh;
        height: 100dvh;
        max-height: none;
        border-radius: 0;
      }
      video {
        object-fit: cover;
      }
      img {
        padding-block: 64px 90px;
      }
    }
  `,
})
export class AttachmentPicker implements OnDestroy {
  @Input() disabled = false;
  @Input({ required: true }) conversationId = '';
  @Output() preparing = new EventEmitter<boolean>();
  @Output() prepared = new EventEmitter<PreparedFile>();
  @Output() problem = new EventEmitter<string>();
  @ViewChild('cameraDialog') dialog!: ElementRef<HTMLDialogElement>;
  @ViewChild('preview') preview!: ElementRef<HTMLVideoElement>;
  private element = inject(ElementRef);
  open = signal(false);
  processing = signal(false);
  @ViewChild('native') native!: ElementRef<HTMLInputElement>;
  ready = signal(false);
  single = signal(false);
  switching = signal(false);
  review = signal('');
  error = signal('');
  private photo?: Blob;
  private media = new MediaSession(() => {
    this.ready.set(false);
    this.error.set('Accès caméra interrompu. Vérifiez les réglages du site.');
  });
  ngOnChanges() {
    if (this.dialog?.nativeElement.open) {
      this.stopCamera();
    }
  }
  @HostListener('window:pagehide')
  hide() {
    this.stopCamera();
  }
  @HostListener('document:visibilitychange')
  visibility() {
    if (document.hidden && this.dialog.nativeElement.open && !this.review()) {
      this.stopCamera();
    }
  }
  interruptCapture() {
    if (this.dialog.nativeElement.open && !this.review()) {
      this.stopCamera();
    }
  }
  private destroyed = false;
  private cameraRequest = 0;
  @HostListener('document:click', ['$event'])
  outside(event: Event) {
    if (!this.element.nativeElement.contains(event.target)) {
      this.open.set(false);
    }
  }
  @HostListener('document:keydown.escape')
  close() {
    this.open.set(false);
  }
  async choose(input: HTMLInputElement, photo: boolean) {
    const file = input.files?.[0];
    input.value = '';
    if (file) {
      await this.process(photo ? preparePhoto(file) : prepareDocument(file));
    }
  }
  private async process(task: Promise<PreparedFile>) {
    const conversationId = this.conversationId;
    this.processing.set(true);
    this.preparing.emit(true);
    try {
      const file = await task;
      if (!this.destroyed && !this.disabled && this.conversationId === conversationId) {
        this.prepared.emit(file);
      }
    } catch (error) {
      this.problem.emit(error instanceof Error ? error.message : 'Fichier indisponible.');
    } finally {
      this.processing.set(false);
      this.preparing.emit(false);
    }
  }
  camera() {
    this.open.set(false);
    if (
      !navigator.mediaDevices?.getUserMedia ||
      typeof MediaStream === 'undefined' ||
      !this.dialog.nativeElement.showModal
    ) {
      this.native.nativeElement.click();
      return;
    }
    if (this.dialog.nativeElement.open) {
      return;
    }
    this.dialog.nativeElement.showModal();
    void this.start();
  }
  private clearPhoto() {
    if (this.review()) {
      URL.revokeObjectURL(this.review());
    }
    this.review.set('');
    this.photo = undefined;
  }
  async start(flip = false) {
    if (this.switching()) {
      return;
    }
    this.clearPhoto();
    this.error.set('');
    this.switching.set(true);
    const request = ++this.cameraRequest;
    try {
      if (flip) {
        await this.media.flip();
      } else {
        await this.media.open(
          false,
          this.media.facing === 'user' && this.hasCaptured ? 'user' : 'environment',
        );
      }
    } catch (error) {
      if (request === this.cameraRequest) {
        this.error.set(mediaError(error));
      }
    } finally {
      if (request === this.cameraRequest) {
        const video = this.preview.nativeElement;
        video.muted = true;
        video.srcObject = this.media.stream;
        this.ready.set(this.media.stream.getVideoTracks().length > 0);
        this.single.set(this.media.single);
        this.switching.set(false);
      }
    }
  }
  private hasCaptured = false;
  capture() {
    const video = this.preview.nativeElement;
    if (!video.videoWidth || !this.ready()) {
      return;
    }
    const canvas = document.createElement('canvas');
    canvas.width = video.videoWidth;
    canvas.height = video.videoHeight;
    canvas.getContext('2d')!.drawImage(video, 0, 0);
    this.ready.set(false);
    this.hasCaptured = true;
    this.media.close();
    video.srcObject = null;
    const request = this.cameraRequest;
    canvas.toBlob(
      (blob) => {
        if (request !== this.cameraRequest) {
          return;
        }
        if (!blob) {
          this.error.set('Capture impossible.');
          return;
        }
        this.photo = blob;
        this.review.set(URL.createObjectURL(blob));
      },
      'image/jpeg',
      0.95,
    );
  }
  usePhoto() {
    const photo = this.photo;
    if (!photo) {
      return;
    }
    this.stopCamera();
    void this.process(preparePhoto(photo));
  }
  stopCamera() {
    this.cameraRequest++;
    this.media.close();
    this.clearPhoto();
    this.ready.set(false);
    this.switching.set(false);
    this.preview.nativeElement.srcObject = null;
    this.dialog.nativeElement.close();
  }
  ngOnDestroy() {
    this.destroyed = true;
    this.stopCamera();
  }
}
