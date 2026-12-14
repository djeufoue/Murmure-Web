import {
  AfterViewInit,
  Component,
  ElementRef,
  inject,
  Input,
  OnDestroy,
  signal,
} from '@angular/core';
import { Message } from './models';
@Component({
  selector: 'app-attachment-viewer',
  template: ` @if (message.attachment; as file) {
    @if (file.kind === 'photo') {
      <button
        type="button"
        class="photo"
        aria-label="Agrandir la photo"
        (click)="source() ? viewer.showModal() : load()"
        [disabled]="loading()"
      >
        @if (source()) {
          <img [src]="source()" alt="Photo jointe" loading="lazy" />
        } @else {
          {{ error() ? 'Réessayer' : 'Chargement…' }}
        }
      </button>
      <dialog #viewer aria-label="Photo agrandie" (click)="viewer.close()">
        <button type="button" aria-label="Fermer la photo">×</button>
        @if (source()) {
          <img [src]="source()" alt="Photo agrandie" />
        }
      </dialog>
    } @else {
      <button type="button" class="document" (click)="load()" [disabled]="loading()">
        <span aria-hidden="true">↓</span
        ><span
          >{{ file.name
          }}<small>{{
            loading() ? 'Déchiffrement…' : 'Télécharger · ' + size + ' Ko'
          }}</small></span
        >
      </button>
    }
    @if (error()) {
      <small role="alert">Fichier inaccessible ou invalide.</small>
    }
  }`,
  styles: `
    :host {
      display: block;
      margin: 0 0 6px;
      max-width: 100%;
    }
    button {
      color: inherit;
    }
    .photo {
      padding: 0;
      background: #15352f10;
      display: grid;
      place-items: center;
      overflow: hidden;
      border-radius: 11px;
      width: min(270px, 56vw);
      min-height: 95px;
      cursor: zoom-in;
    }
    .photo img {
      width: 100%;
      max-height: 330px;
      object-fit: contain;
    }
    .document {
      display: flex;
      text-align: left;
      align-items: center;
      gap: 12px;
      padding: 12px;
      border-radius: 10px;
      background: #23493b0d;
      max-width: min(290px, 55vw);
      overflow-wrap: anywhere;
    }
    .document span:first-child {
      font-size: 22px;
      color: white;
      background: #765ec1;
      padding: 6px 10px;
      border-radius: 8px;
    }
    small {
      display: block;
      margin-top: 4px;
    }
    dialog {
      padding: 0;
      border: none;
      background: none;
      overflow: visible;
      max-width: 96vw;
      max-height: 94dvh;
    }
    dialog::backdrop {
      background: #071512ec;
    }
    dialog img {
      display: block;
      max-width: 96vw;
      max-height: 90dvh;
      object-fit: contain;
    }
    dialog button {
      position: fixed;
      top: 12px;
      right: 12px;
      color: white;
      border-radius: 50%;
      background: #162723cc;
      font-size: 28px;
      width: 44px;
      height: 44px;
    }
  `,
})
export class AttachmentViewer implements AfterViewInit, OnDestroy {
  @Input({ required: true }) message!: Message;
  @Input({ required: true }) fetchFile!: (message: Message) => Promise<Blob>;
  source = signal('');
  loading = signal(false);
  error = signal(false);
  private destroyed = false;
  private element = inject(ElementRef);
  private observer?: IntersectionObserver;
  get size() {
    return Math.ceil(this.message.attachment!.size / 1024);
  }
  ngAfterViewInit() {
    if (this.message.attachment?.kind === 'photo') {
      this.observer = new IntersectionObserver(
        (entries) => {
          if (entries.some((entry) => entry.isIntersecting)) {
            this.observer?.disconnect();
            void this.load();
          }
        },
        { rootMargin: '160px' },
      );
      this.observer.observe(this.element.nativeElement);
    }
  }
  async load() {
    if (this.destroyed || this.loading() || this.source()) {
      return;
    }
    this.loading.set(true);
    this.error.set(false);
    try {
      const blob = await this.fetchFile(this.message);
      if (this.destroyed) {
        return;
      }
      const url = URL.createObjectURL(blob);
      if (this.message.attachment?.kind === 'photo') {
        this.source.set(url);
      } else {
        const link = document.createElement('a');
        link.download = this.message.attachment!.name;
        link.href = url;
        link.click();
        setTimeout(() => URL.revokeObjectURL(url), 30000);
      }
    } catch {
      this.error.set(true);
    } finally {
      this.loading.set(false);
    }
  }
  ngOnDestroy() {
    this.destroyed = true;
    this.observer?.disconnect();
    if (this.source()) {
      URL.revokeObjectURL(this.source());
    }
  }
}
