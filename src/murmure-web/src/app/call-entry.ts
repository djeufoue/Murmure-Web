import { Component, computed, input, output } from '@angular/core';
import { DatePipe } from '@angular/common';
import { CallRecord } from './models';

@Component({
  selector: 'app-call-entry',
  imports: [DatePipe],
  host: { '[class.outgoing]': 'record().outgoing', '[class.missed]': 'missed()' },
  template: ` <div class="card">
    <span class="icon">
      <svg viewBox="0 0 24 24" aria-hidden="true">
        @if (record().video) {
          <rect x="2" y="5" width="14" height="14" rx="3" />
          <path d="m16 10 6-4v12l-6-4" />
        } @else {
          <path d="M4 3h4l2 5-3 2a16 16 0 0 0 7 7l2-3 5 2v4c0 1-1 2-3 1C9 19 4 14 3 6q-.5-3 1-3Z" />
        }
      </svg>
    </span>
    <div class="details">
      <strong>{{ label() }}</strong>
      <div class="facts">
        <svg viewBox="0 0 16 16" aria-hidden="true">
          @if (record().outgoing) {
            <path d="M3 13 13 3M4 3h9v9" />
          } @else {
            <path d="M13 3 3 13M12 13H3V4" />
          }
        </svg>
        {{ record().outgoing ? 'Sortant' : 'Entrant' }}
        @if (record().outcome === 'completed') {
          · {{ duration() }}
        }
      </div>
      <time [attr.datetime]="record().createdAt | date: 'yyyy-MM-ddTHH:mm:ssZZZZZ'">{{
        record().createdAt | date: 'dd/MM/yyyy · HH:mm'
      }}</time>
    </div>
    <button
      type="button"
      [disabled]="disabled()"
      (click)="callback.emit()"
      [attr.aria-label]="
        (record().video ? 'Rappeler en vidéo' : 'Rappeler en audio') + ' · ' + label()
      "
    >
      Rappeler
    </button>
  </div>`,
  styles: `
    :host {
      display: flex;
      flex: none;
      --accent: var(--green);
    }
    :host(.outgoing) {
      justify-content: flex-end;
    }
    :host(.missed) {
      --accent: #a63342;
    }
    .card {
      display: flex;
      align-items: center;
      gap: 11px;
      padding: 13px 14px;
      border: 1px solid var(--line);
      border-radius: 4px 18px 18px 18px;
      background: white;
      max-width: 100%;
      width: 306px;
    }
    :host(.outgoing) .card {
      border-radius: 18px 4px 18px 18px;
      background: #e4efdf;
      border-color: #d9e8d4;
    }
    .icon {
      display: grid;
      place-items: center;
      width: 39px;
      height: 39px;
      flex: none;
      border-radius: 50%;
      background: #eef5ef;
      color: var(--accent);
    }
    :host(.missed) .icon {
      background: #feedef;
    }
    svg {
      stroke: currentColor;
      stroke-width: 1.9;
      stroke-linejoin: round;
      stroke-linecap: round;
      fill: none;
      width: 21px;
      height: 21px;
    }
    .facts {
      display: flex;
      gap: 4px;
      align-items: center;
      font-size: 12px;
      margin: 5px 0 3px;
      color: #47695f;
    }
    .facts svg {
      width: 13px;
      height: 13px;
      color: var(--accent);
    }
    .details {
      flex: 1;
      min-width: 0;
    }
    strong {
      font-size: 14px;
      color: var(--accent);
    }
    time {
      color: #567269;
      font-size: 11px;
    }
    button {
      background: transparent;
      color: var(--green);
      font-weight: 600;
      font-size: 13px;
      min-height: 44px;
      border-radius: 14px;
      padding: 0 6px;
    }
    button:hover {
      background: #31695912;
    }
    @media (max-width: 360px) {
      .card {
        gap: 7px;
        padding: 10px 8px;
      }
      .icon {
        height: 32px;
        width: 32px;
      }
      strong {
        font-size: 13px;
      }
    }
  `,
})
export class CallEntry {
  readonly record = input.required<CallRecord>();
  readonly disabled = input(false);
  readonly callback = output<void>();
  readonly missed = computed(() => this.record().outcome === 'missed' && !this.record().outgoing);
  readonly label = computed(() => {
    const item = this.record();
    const kind = item.video ? 'Appel vidéo' : 'Appel audio';
    switch (item.outcome) {
      case 'missed':
        return kind + (item.outgoing ? ' sans réponse' : ' manqué');
      case 'declined':
        return kind + ' refusé';
      case 'failed':
        return kind + ' échoué';
      default:
        return kind;
    }
  });
  readonly duration = computed(() => {
    const seconds = this.record().durationSeconds;
    const hours = Math.floor(seconds / 3600),
      minutes = Math.floor((seconds % 3600) / 60);
    return [
      hours ? hours + ' h' : '',
      minutes ? minutes + ' min' : '',
      seconds % 60 ? (seconds % 60) + ' s' : '',
    ]
      .filter(Boolean)
      .join(' ');
  });
}
