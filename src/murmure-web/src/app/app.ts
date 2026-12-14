import { CallEntry } from './call-entry';
import { CallComponent } from './call';
import { ChatViewport } from './chat-viewport';
import { ElementRef } from '@angular/core';
import { AttachmentPicker } from './attachment-picker';
import { AttachmentViewer } from './attachment-viewer';
import { PreparedFile } from './attachments';
import { VoicePlayer } from './voice-player';
import { VoiceRecorder, VoiceDraft, measureAudioDuration } from './voice-recorder';
import {
  ChangeDetectorRef,
  computed,
  ViewChild,
  ViewChildren,
  QueryList,
  Component,
  OnDestroy,
  HostListener,
  inject,
  signal,
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { MessageGesturesDirective } from './message-gestures.directive';
import { AutoResizeDirective } from './auto-resize.directive';
import * as signalR from '@microsoft/signalr';
import {
  fileHash,
  encodeFile,
  generateIdentityKeys,
  getKeyFingerprint,
  generateRecoverySecret,
  encryptPrivateKeyBackup,
  restorePrivateKey,
  encryptAndSignPayload,
  decryptAndVerifyPayload,
  validateMessage,
} from './crypto-core.mjs';
import {
  storePrivateKey,
  loadPrivateKey,
  removePrivateKey,
  verifyContactKey,
  changedFingerprint,
  acceptContactKey,
} from './vault';
import { CallRecord, Conversation, Me, Message, Pair, RecordMessage, Quote } from './models';

@Component({
  selector: 'app-root',
  imports: [
    CallComponent,
    CallEntry,
    ChatViewport,
    CommonModule,
    FormsModule,
    AutoResizeDirective,
    MessageGesturesDirective,
    VoiceRecorder,
    VoicePlayer,
    AttachmentPicker,
    AttachmentViewer,
  ],
  templateUrl: './app.html',
  styleUrls: ['./shell-and-login.css', './app.css'],
})
export class App implements OnDestroy {
  private changeDetector = inject(ChangeDetectorRef);
  me = signal<Me | null>(null);
  ready = signal(false);
  unlocked = signal(false);
  busy = signal(false);
  notice = signal('');
  conversations = signal<Conversation[]>([]);
  selected = signal<Conversation | null>(null);
  messages = signal<Message[]>([]);
  readonly callRecords = signal<CallRecord[]>([]);
  readonly olderCalls = signal(false);
  readonly timeline = computed(() => {
    const rows: { key: string; time: number; message?: Message; call?: CallRecord }[] =
      this.messages().map((message) => ({
        key: 'message-' + message.id,
        time: message.createdAt,
        message,
      }));
    for (const call of this.callRecords()) {
      rows.push({ key: 'call-' + call.id, time: call.createdAt, call });
    }
    return rows.sort((a, b) => a.time - b.time);
  });
  private callPage = 0;
  private historyVersion = '';
  private clearCalls() {
    this.callPage++;
    this.historyVersion = '';
    this.callRecords.set([]);
    this.olderCalls.set(false);
  }
  private async syncCalls(conversation: Conversation) {
    const version =
      conversation.id + ':' + conversation.lastCallAt + ':' + conversation.missedCallCount;
    if (!conversation.lastCallAt || this.historyVersion === version) {
      return;
    }
    this.historyVersion = version;
    try {
      await this.loadCalls();
    } catch {
      if (this.historyVersion === version) {
        this.historyVersion = '';
        this.notice.set('Historique des appels indisponible. Actualisez la conversation.');
      }
    }
  }
  async loadCalls(older = false) {
    const chat = this.selected();
    if (!chat || chat.changedFingerprint || chat.status !== 'Accepted') {
      return;
    }
    const page = this.callPage;
    const before = older ? this.callRecords().at(-1)?.id : null;
    const response = await this.requestApi<{ items: CallRecord[]; hasMore: boolean }>(
      '/conversations/' + chat.id + '/calls' + (before ? '?before=' + before : ''),
    );
    if (page !== this.callPage || this.selected()?.id !== chat.id) {
      return;
    }
    const pane = document.querySelector('.messages');
    const bottom = !pane || pane.scrollHeight - pane.scrollTop - pane.clientHeight < 100;
    const records = new Map(this.callRecords().map((item) => [item.id, item]));
    let added = false;
    for (const entry of response.items) {
      const previous = records.get(entry.id);
      if (!previous) {
        added = true;
      }
      records.set(entry.id, previous && !previous.unseen ? { ...entry, unseen: false } : entry);
    }
    if (older || !this.callRecords().length) {
      this.olderCalls.set(response.hasMore);
    }
    this.callRecords.set([...records.values()].sort((a, b) => b.createdAt - a.createdAt));
    if (!older && added && bottom) {
      this.scrollBottom();
    }
  }
  connected = signal(false);
  showSettings = signal(false);
  typing = signal(false);
  inbox = signal<any[]>([]);
  sessions = signal<any[]>([]);
  pairs = signal<Pair[]>([]);
  email = '';
  code = '';
  challengeId = '';
  handle = '';
  displayName = '';
  secret = '';
  secretSaved = false;
  generatedSecret = '';
  privateKey = '';
  newPrivateKey = '';
  newPublicKey = '';
  contact = '';
  @ViewChild(ChatViewport, { static: true }) viewport!: ChatViewport;
  @ViewChild('messagePane') set messagePane(value: ElementRef<HTMLElement> | undefined) {
    this.viewport.observe(value?.nativeElement);
    this.ime = false;
  }
  ime = false;
  draft = '';
  editing: Message | null = null;
  @ViewChild(AttachmentPicker) picker?: AttachmentPicker;
  @ViewChild(VoiceRecorder) voiceRecorder?: VoiceRecorder;
  audioUrls = signal<Record<string, string>>({});
  preparingFile = signal(false);
  fileDraft = signal<PreparedFile | null>(null);
  filePreview = signal('');
  setFile(file: PreparedFile | null) {
    if (this.filePreview()) {
      URL.revokeObjectURL(this.filePreview());
    }
    this.filePreview.set(file?.kind === 'photo' ? URL.createObjectURL(file.blob) : '');
    this.fileDraft.set(file);
    if (file) {
      this.emojiPickerOpen.set(false);
      this.voiceRecorder?.reset();
    }
  }
  leaveConversation() {
    this.clearConversationMedia();
    this.selected.set(null);
    this.messages.set([]);
    this.clearCalls();
    this.draft = '';
    this.quotes = [];
    this.editing = null;
  }
  loadFile = async (message: Message): Promise<Blob> => {
    const conversation = this.selected();
    const account = this.me();
    const file = message.attachment;
    if (!conversation || !file || !account || conversation.id !== message.conversationId) {
      throw new Error();
    }
    const { ciphertext } = await this.requestApi<{ ciphertext: string }>(
      '/conversations/' + conversation.id + '/messages/' + message.id + '/attachment',
    );
    if ((await fileHash(ciphertext)) !== file.hash) {
      throw new Error();
    }
    const sender =
      message.senderId === account.id
        ? account.publicKey
        : this.contactSigningKey(message, conversation);
    const payload = await decryptAndVerifyPayload(ciphertext, this.privateKey, sender);
    if (
      payload.kind !== 'attachment' ||
      payload.id !== message.id ||
      payload.conversationId !== conversation.id ||
      payload.senderId !== message.senderId ||
      typeof payload.bytes !== 'string' ||
      payload.bytes.length !== 4 * Math.ceil(file.size / 3)
    ) {
      throw new Error();
    }
    const binary = atob(payload.bytes);
    if (
      binary.length !== file.size ||
      (file.kind === 'photo' && !binary.startsWith('\xff\xd8\xff'))
    ) {
      throw new Error();
    }
    const bytes = new Uint8Array(binary.length);
    for (let index = 0; index < binary.length; index++) {
      bytes[index] = binary.charCodeAt(index);
    }
    return new Blob([bytes], {
      type: file.kind === 'photo' ? 'image/jpeg' : 'application/octet-stream',
    });
  };
  private clearConversationMedia(): void {
    this.preparingFile.set(false);
    this.setFile(null);
    Object.values(this.audioUrls()).forEach((url) => URL.revokeObjectURL(url));
    this.audioUrls.set({});
  }

  async loadVoice(message: Message): Promise<void> {
    const conversation = this.selected();
    if (!conversation || !message.audio) return;
    const { ciphertext } = await this.requestApi<{ ciphertext: string }>(
      '/conversations/' + conversation.id + '/messages/' + message.id + '/audio',
    );
    if ((await fileHash(ciphertext)) !== message.audio.hash)
      throw new Error('Fichier audio altéré.');
    const sender =
      message.senderId === this.me()!.id
        ? this.me()!.publicKey
        : this.contactSigningKey(message, conversation);
    const payload = await decryptAndVerifyPayload(ciphertext, this.privateKey, sender);
    if (
      payload.id !== message.id ||
      payload.conversationId !== conversation.id ||
      payload.senderId !== message.senderId ||
      typeof payload.bytes !== 'string' ||
      payload.bytes.length > 8 * 1024 * 1024
    ) {
      throw new Error('Signature ou contexte du vocal invalide.');
    }
    const bytes = Uint8Array.from(atob(payload.bytes), (value) => value.charCodeAt(0));
    const blob = new Blob([bytes], { type: message.audio.mime });
    await measureAudioDuration(blob);
    if (
      this.selected()?.id !== conversation.id ||
      this.selected()?.status !== 'Accepted' ||
      !this.unlocked()
    )
      return;
    const previous = this.audioUrls()[message.id];
    if (previous) URL.revokeObjectURL(previous);
    this.audioUrls.update((urls) => ({ ...urls, [message.id]: URL.createObjectURL(blob) }));
  }

  readonly reactionEmojis = ['👍', '❤️', '😂', '😮', '😢', '🙏', '🎉', '🔥'];
  async reactToMessage(emoji: string): Promise<void> {
    const message = this.actionMessage();
    const conversation = this.selected();
    if (!message || !conversation || !this.reactionEmojis.includes(emoji)) {
      return;
    }
    if (this.archived(message) || conversation.changedFingerprint) {
      return;
    }
    await verifyContactKey(this.me()!.id, conversation.peer.id, conversation.peer.publicKey);
    const current = this.messages().find((item) => item.id === message.id);
    const remove = current?.decryptedReactions?.some(
      (item) => item.userId === this.me()!.id && item.emoji === emoji,
    );
    const ciphertext = remove
      ? null
      : await encryptAndSignPayload(
          {
            kind: 'reaction',
            messageId: message.id,
            conversationId: conversation.id,
            userId: this.me()!.id,
            emoji,
          },
          this.privateKey,
          [this.me()!.publicKey, conversation.peer.publicKey],
        );
    await this.requestApi(
      '/conversations/' + conversation.id + '/messages/' + message.id + '/reaction',
      'PUT',
      { ciphertext },
    );
    this.closeMessageMenu();
    await this.loadMessages();
  }
  @ViewChildren(VoicePlayer) voicePlayers?: QueryList<VoicePlayer>;

  onVoiceStarted(message: Message): void {
    this.voicePlayers?.forEach((player) => {
      if (player.messageId !== message.id) player.pause();
    });
    this.run('markVoicePlayed', message);
  }

  playNextVoice(message: Message): void {
    if (
      this.selected()?.changedFingerprint ||
      this.showPeerProfile() ||
      this.selected()?.status !== 'Accepted'
    )
      return;

    const messages = this.messages();
    const index = messages.findIndex((item) => item.id === message.id);
    const nextMessage = index >= 0 ? messages[index + 1] : undefined;

    if (!nextMessage?.audio || nextMessage.invalid || nextMessage.pending || nextMessage.failed) {
      return;
    }

    this.voicePlayers?.find((player) => player.messageId === nextMessage.id)?.play();
  }

  async markVoicePlayed(message: Message): Promise<void> {
    if (message.senderId === this.me()?.id || message.playedAt) {
      return;
    }
    await this.requestApi('/conversations/' + message.conversationId + '/receipts', 'POST', {
      messageIds: [message.id],
      read: true,
      played: true,
    });
  }

  async sendVoice(draft: VoiceDraft): Promise<void> {
    await this.sendMessage(draft);
  }
  quotes: Quote[] = [];
  showPeerProfile = signal(false);

  openPeerProfile(): void {
    this.voiceRecorder?.reset();
    this.showPeerProfile.set(true);
  }

  actionMessage = signal<Message | null>(null);
  emojiPickerOpen = signal(false);
  readonly emojis = [
    '😀',
    '😃',
    '😁',
    '😂',
    '🤣',
    '😊',
    '😍',
    '🥰',
    '😘',
    '😎',
    '🤔',
    '😮',
    '😢',
    '😭',
    '😅',
    '😴',
    '😡',
    '🥳',
    '👍',
    '👎',
    '👏',
    '🙌',
    '🙏',
    '💪',
    '❤️',
    '💔',
    '💕',
    '🔥',
    '✨',
    '🎉',
    '✅',
    '👋',
    '🌞',
    '🌷',
    '🎂',
    '☕',
  ];

  async deleteMessage(message: Message): Promise<void> {
    if (message.senderId !== this.me()?.id || message.deletedAt) return;

    await this.requestApi(
      '/conversations/' + message.conversationId + '/messages/' + message.id,
      'DELETE',
    );
    this.closeMessageMenu();
    await this.loadMessages();
  }

  openMessageMenu(message: Message): void {
    if (
      this.archived(message) ||
      message.deletedAt ||
      message.invalid ||
      message.pending ||
      message.failed
    ) {
      return;
    }
    this.actionMessage.set(message);
    requestAnimationFrame(() =>
      document.querySelector<HTMLButtonElement>('.message-menu button')?.focus(),
    );
  }

  @HostListener('document:keydown', ['$event'])
  keepFocusInMessageMenu(event: KeyboardEvent): void {
    if (!this.actionMessage() || event.key !== 'Tab') {
      return;
    }
    const buttons = Array.from(
      document.querySelectorAll<HTMLButtonElement>('.message-menu button'),
    );
    const currentIndex = buttons.indexOf(document.activeElement as HTMLButtonElement);
    const nextIndex = (currentIndex + (event.shiftKey ? -1 : 1) + buttons.length) % buttons.length;
    event.preventDefault();
    buttons[nextIndex]?.focus();
  }

  @HostListener('document:keydown.escape')
  closeMessageMenu(): void {
    this.actionMessage.set(null);
    this.emojiPickerOpen.set(false);
    document.querySelector<HTMLTextAreaElement>('.composer textarea')?.focus();
  }

  replyToMessage(message: Message): void {
    if (message.deletedAt || this.archived(message)) return;
    this.chooseQuote(message);
    this.actionMessage.set(null);
    document.querySelector<HTMLTextAreaElement>('.composer textarea')?.focus();
  }

  editFromMenu(message: Message): void {
    this.edit(message);
    this.actionMessage.set(null);
    document.querySelector<HTMLTextAreaElement>('.composer textarea')?.focus();
  }

  insertEmoji(emoji: string): void {
    const textarea = document.querySelector<HTMLTextAreaElement>('.composer textarea');
    if (!textarea) {
      return;
    }
    const start = textarea.selectionStart;
    const end = textarea.selectionEnd;
    const updatedDraft = this.draft.slice(0, start) + emoji + this.draft.slice(end);
    if (updatedDraft.length > 4000) {
      return;
    }
    this.draft = updatedDraft;
    this.composing();
    this.emojiPickerOpen.set(false);
    requestAnimationFrame(() => {
      textarea.focus();
      textarea.setSelectionRange(start + emoji.length, start + emoji.length);
    });
  }

  recoveryInput = '';
  localMailbox = false;
  myFingerprint = '';
  peerFingerprint = '';
  pairing: Pair | null = null;
  pairingKey = '';
  pairingFingerprint = '';
  pairFingerprints: Record<string, string> = {};
  authMode: 'login' | 'register' | 'reset' = 'login';
  password = '';
  confirmation = '';
  notificationEnabled = false;
  callPushEnabled = signal(false);
  pushKey = signal('');
  readonly pushHelp = signal('Vérification des alertes sur cet appareil…');
  readonly appleMobile =
    /iPhone|iPad|iPod/.test(navigator.userAgent) ||
    (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
  private pushEvent = (event: MessageEvent) => {
    if (event.data?.checkActivity && event.source instanceof ServiceWorker) {
      void this.openInvitation();
    }
  };
  private async openInvitation() {
    if (this.unlocked() && this.hub?.state === signalR.HubConnectionState.Disconnected) {
      await this.connectRealtime();
    }
    if (!this.connected()) {
      location.hash = 'activity';
      return;
    }
    await this.refreshConversations().catch(() => {});
    const item = await this.call.pending();
    if (!item && !this.call.active()) {
      this.notice.set('Appel manqué ou déjà traité.');
    }
  }
  private async pushSettings() {
    if (
      this.appleMobile &&
      !matchMedia('(display-mode: standalone)').matches &&
      !(navigator as Navigator & { standalone?: boolean }).standalone
    ) {
      this.pushHelp.set(
        'Sur iPhone ou iPad, ouvrez Murmure dans Safari, touchez Partager puis Sur l’écran d’accueil. Lancez Murmure depuis son icône et revenez ici pour autoriser les alertes (iOS 16.4 ou ultérieur).',
      );
      return;
    }
    if (
      !('serviceWorker' in navigator) ||
      !('PushManager' in window) ||
      !('Notification' in window)
    ) {
      this.pushHelp.set(
        'Ce navigateur ne permet pas les alertes hors du site. Essayez un navigateur à jour.',
      );
      return;
    }
    const settings = await this.requestApi('/call-push');
    this.pushKey.set(settings.publicKey || '');
    this.pushHelp.set('Les alertes d’appel sont indisponibles sur ce serveur.');
    if (Notification.permission === 'denied') {
      this.pushKey.set('');
      this.pushHelp.set(
        'Les notifications sont bloquées. Autorisez-les dans les réglages de votre appareil puis rouvrez Murmure.',
      );
    }
    if (!this.pushKey() || Notification.permission !== 'granted') {
      return;
    }
    const registration = await navigator.serviceWorker.getRegistration();
    const subscription = await registration?.pushManager.getSubscription();
    if (subscription && localStorage.getItem('murmure-call-consent') === this.me()?.id) {
      await this.registerPush(subscription);
    }
  }
  private async registerPush(subscription: PushSubscription) {
    const value = subscription.toJSON();
    await this.requestApi('/call-push', 'POST', {
      endpoint: value.endpoint,
      p256dh: value.keys?.['p256dh'],
      auth: value.keys?.['auth'],
    });
    localStorage.setItem('murmure-call-consent', this.me()!.id);
    this.callPushEnabled.set(true);
  }
  async togglePush() {
    if (this.callPushEnabled()) {
      await this.requestApi('/call-push', 'DELETE');
      localStorage.removeItem('murmure-call-consent');
      this.callPushEnabled.set(false);
      const registration = await navigator.serviceWorker.getRegistration();
      await (await registration?.pushManager.getSubscription())?.unsubscribe();
      return;
    }
    if ((await Notification.requestPermission()) !== 'granted') {
      throw new Error('Notifications non autorisées.');
    }
    const registration = await navigator.serviceWorker.getRegistration();
    if (!registration?.active) {
      throw new Error('Service indisponible. Rechargez Murmure.');
    }
    const key = Uint8Array.from(atob(this.pushKey().replace(/-/g, '+').replace(/_/g, '/')), (c) =>
      c.charCodeAt(0),
    );
    await this.registerPush(
      await registration.pushManager.subscribe({
        userVisibleOnly: true,
        applicationServerKey: key,
      }),
    );
  }
  hasOlder = true;

  @ViewChild(CallComponent, { static: true }) call!: CallComponent;
  private hub?: signalR.HubConnection;

  private pulse?: ReturnType<typeof setInterval>;

  private pairTimer?: ReturnType<typeof setInterval>;

  private typingTimer?: ReturnType<typeof setTimeout>;

  private lastTyping = 0;

  private lastActivity = 0;

  private refreshing = false;
  private refreshRequested = false;

  sessionUnavailable = signal(false);
  vaultReadFailed = signal(false);
  manualRecovery = false;
  private checkingVault = false;
  private sessionChannel =
    typeof BroadcastChannel === 'function' ? new BroadcastChannel('murmure-session') : null;

  constructor() {
    navigator.serviceWorker?.addEventListener('message', this.pushEvent);
    if (this.sessionChannel) {
      this.sessionChannel.onmessage = ({ data }) => {
        if (data === 'session-changed' || (data === 'vault-ready' && !this.unlocked())) {
          location.reload();
        }
      };
    }
    void this.executeAction(() => this.initialize());
  }

  ngOnDestroy() {
    navigator.serviceWorker?.removeEventListener('message', this.pushEvent);
    this.sessionChannel?.close();
    this.clearConversationMedia();
    clearInterval(this.receiptTimer);
    clearInterval(this.pulse);
    clearInterval(this.pairTimer);
    void this.hub?.stop();
  }

  // API dates use ISO 8601 with an offset. JavaScript dates use epoch milliseconds.
  private normalizeApiDates(value: any): any {
    if (Array.isArray(value)) return value.map((item) => this.normalizeApiDates(item));
    if (value && typeof value === 'object') {
      for (const key of Object.keys(value)) {
        if (key.endsWith('At') && typeof value[key] === 'string') {
          value[key] = Date.parse(value[key]);
        } else {
          value[key] = this.normalizeApiDates(value[key]);
        }
      }
    }
    return value;
  }

  messageInfo = signal<Message | null>(null);
  private receiptTimer = setInterval(() => void this.confirmVisibleMessages(), 2000);
  private confirmingReceipts = false;

  async confirmVisibleMessages(): Promise<void> {
    const conversation = this.selected();
    if (!conversation || conversation.status !== 'Accepted' || this.confirmingReceipts) return;
    this.confirmingReceipts = true;
    try {
      const incoming = this.messages().filter(
        (message) => message.senderId !== this.me()?.id && !message.invalid,
      );
      const delivered = incoming
        .filter((message) => !message.deliveredAt)
        .map((message) => message.id);
      if (delivered.length)
        await this.requestApi('/conversations/' + conversation.id + '/receipts', 'POST', {
          messageIds: delivered.slice(0, 100),
          read: false,
        });
      if (
        document.visibilityState === 'visible' &&
        document.hasFocus() &&
        !this.showSettings() &&
        !this.showPeerProfile() &&
        !document.querySelector('dialog[open]')
      ) {
        const pane = document.querySelector('.messages')?.getBoundingClientRect();
        const seenCalls = this.callRecords()
          .filter((entry) => {
            if (!entry.unseen || !pane) {
              return false;
            }
            const bounds = document.getElementById('call-' + entry.id)?.getBoundingClientRect();
            return bounds && bounds.bottom > pane.top && bounds.top < pane.bottom;
          })
          .slice(0, 100)
          .map((entry) => entry.id);
        if (seenCalls.length && this.selected()?.id === conversation.id) {
          await this.requestApi(
            '/conversations/' + conversation.id + '/calls/seen',
            'POST',
            seenCalls,
          );
          if (this.selected()?.id !== conversation.id) {
            return;
          }
          this.callRecords.update((items) =>
            items.map((entry) =>
              seenCalls.includes(entry.id) ? { ...entry, unseen: false } : entry,
            ),
          );
          if (!this.connected()) {
            await this.refreshConversations();
          }
        }
        const read = incoming
          .filter((message) => {
            const bounds = document
              .getElementById('message-' + message.id)
              ?.getBoundingClientRect();
            return (
              !message.readAt &&
              pane &&
              bounds &&
              bounds.bottom > pane.top &&
              bounds.top < pane.bottom
            );
          })
          .map((message) => message.id);
        if (read.length)
          await this.requestApi('/conversations/' + conversation.id + '/receipts', 'POST', {
            messageIds: read.slice(0, 100),
            read: true,
          });
      }
    } catch {
      /* Reconnection retries unconfirmed receipts. */
    } finally {
      this.confirmingReceipts = false;
    }
  }

  async requestApi<T = any>(path: string, method = 'GET', body?: unknown): Promise<T> {
    const response = await fetch('/api' + path, {
      method,
      headers: { 'Content-Type': 'application/json', 'X-Murmure': '1' },
      credentials: 'same-origin',
      body: body === undefined ? undefined : JSON.stringify(body),
    });

    if (!response.ok) {
      if (response.status === 401 && this.me()) {
        // Drop the entire in-memory conversation state on session revocation.
        // The existing local vault is still needed after a password reset.
        this.unlocked.set(false);
        this.me.set(null);
        location.reload();
      }

      const data = await response.json().catch(() => ({}));
      throw new Error(
        data.error ||
          (
            {
              401: 'Connectez-vous pour continuer.',
              404: 'Élément introuvable.',
              429: 'Trop de demandes. Patientez un instant.',
            } as any
          )[response.status] ||
          'Opération impossible.',
      );
    }

    return response.status === 204
      ? (undefined as T)
      : this.normalizeApiDates(await response.json());
  }
  run(name: string, argument?: any) {
    void this.executeAction(() => (this as any)[name](argument));
  }

  async executeAction(operation: () => Promise<unknown>) {
    if (this.busy()) {
      return;
    }
    this.busy.set(true);
    this.notice.set('');
    try {
      await operation();
    } catch (error) {
      this.notice.set(error instanceof Error ? error.message : 'Une erreur est survenue.');
    } finally {
      this.busy.set(false);
      this.changeDetector.markForCheck();
    }
  }

  emailDelivery = signal('email');
  localDevelopment = signal(false);

  async initialize() {
    this.sessionUnavailable.set(false);
    this.ready.set(false);
    // Seule une absence de session confirmée doit afficher la connexion.
    for (let attempt = 0; attempt < 3; attempt++) {
      try {
        const response = await fetch('/api/me', {
          credentials: 'same-origin',
          cache: 'no-store',
          signal: AbortSignal.timeout(10000),
        });
        if (response.status === 401 && attempt === 0) {
          // Un autre onglet peut être en train de renouveler le cookie.
          await new Promise((resolve) => setTimeout(resolve, 350));
          continue;
        }
        if (response.status === 401) {
          this.me.set(null);
          break;
        }
        if (!response.ok) {
          throw new Error();
        }
        this.me.set(this.normalizeApiDates(await response.json()));
        break;
      } catch {
        if (attempt === 2) {
          this.sessionUnavailable.set(true);
          return;
        }
        await new Promise((resolve) => setTimeout(resolve, 1000));
      }
    }
    try {
      if (this.me()) {
        await this.loadVault();
      }
    } finally {
      this.ready.set(true);
      void this.requestApi('/health')
        .then((health) => {
          this.emailDelivery.set(health.emailDelivery);
          this.localDevelopment.set(health.mode === 'local-development');
        })
        .catch(() => {});
    }
  }

  selectAuthMode(mode: 'login' | 'register' | 'reset') {
    this.authMode = mode;
    this.notice.set('');
    this.challengeId = '';
    this.code = '';
    this.password = '';
    this.confirmation = '';
    this.inbox.set([]);
    this.localMailbox = false;
  }

  async submitAuth() {
    this.email = this.email.trim();
    if (this.authMode === 'login') {
      await this.requestApi('/auth/login', 'POST', { email: this.email, password: this.password });
    } else if (!this.challengeId) {
      const response = await this.requestApi('/auth/request', 'POST', {
        email: this.email,
        purpose: this.authMode,
      });
      this.challengeId = response.challengeId;
      this.localMailbox = response.delivery === 'local';
      return;
    } else {
      if (this.password !== this.confirmation) {
        throw new Error('Les deux mots de passe doivent être identiques.');
      }
      const length = [...this.password.normalize()].length;
      if (length < 6 || length > 128) {
        throw new Error('Choisissez un mot de passe de 6 à 128 caractères.');
      }
      await this.requestApi('/auth/verify', 'POST', {
        challengeId: this.challengeId,
        code: this.code.trim(),
        password: this.password,
      });
      if (this.authMode === 'reset') {
        this.selectAuthMode('login');
        this.notice.set('Mot de passe enregistré. Connectez-vous avec votre nouveau mot de passe.');
        return;
      }
    }

    this.selectAuthMode('login');
    this.ready.set(false);
    try {
      this.me.set(await this.requestApi('/me'));
      this.sessionChannel?.postMessage('session-changed');
      await this.loadVault();
    } finally {
      this.ready.set(true);
    }
  }

  async loadInbox() {
    const mail = await this.requestApi<any[]>('/dev/inbox');
    this.inbox.set(mail.filter((item) => item.challengeId === this.challengeId));
  }

  resettingVault = false;
  confirmLoss = false;

  private vaultId() {
    const account = this.me()!;
    return account.keyVersion ? account.id + ':' + account.keyVersion : account.id;
  }

  cancelVaultReset() {
    this.resettingVault = false;
    this.confirmLoss = false;
    this.secretSaved = false;
    this.newPrivateKey = '';
    this.newPublicKey = '';
    this.generatedSecret = '';
    this.selectAuthMode('login');
  }

  async requestVaultCode() {
    if (!this.confirmLoss || !this.resettingVault) {
      return;
    }
    if (!this.newPrivateKey) {
      await this.generateAccountKeys();
    }
    const challenge = await this.requestApi('/account/vault/request', 'POST', {});
    this.code = '';
    this.challengeId = challenge.challengeId;
    this.localMailbox = challenge.delivery === 'local';
    this.inbox.set([]);
  }

  async replaceVault() {
    if (
      !this.resettingVault ||
      !this.confirmLoss ||
      !this.secretSaved ||
      !this.newPrivateKey ||
      !this.challengeId
    ) {
      return;
    }
    const account = this.me()!;
    const keyBackup = await encryptPrivateKeyBackup(this.newPrivateKey, this.generatedSecret);
    await this.requestApi('/account/vault/reset', 'POST', {
      challengeId: this.challengeId,
      code: this.code.trim(),
      confirmLoss: true,
      keyVersion: account.keyVersion,
      publicKey: this.newPublicKey,
      keyBackup,
    });
    const updated = await this.requestApi<Me>('/me');
    if (updated.id !== account.id || updated.publicKey !== this.newPublicKey) {
      throw new Error('Rechargez la page pour vérifier le coffre actif.');
    }
    this.me.set(updated);
    this.privateKey = this.newPrivateKey;
    this.myFingerprint = await getKeyFingerprint(updated.publicKey);
    this.cancelVaultReset();
    await this.rememberVault('session-changed');
    await this.openMessaging();
    if (!this.notice()) {
      this.notice.set('Nouveau coffre ouvert. Vos contacts sont conservés.');
    }
  }

  private async rememberVault(event: 'vault-ready' | 'session-changed' = 'vault-ready') {
    try {
      await storePrivateKey(this.vaultId(), this.privateKey);
    } catch {
      this.notice.set(
        'Coffre ouvert pour cet onglet uniquement. Le navigateur n’a pas pu mémoriser la clé. Conservez votre fichier de récupération.',
      );
      if (event === 'vault-ready') {
        return;
      }
    }
    this.sessionChannel?.postMessage(event);
  }

  private async readMatchingKey() {
    try {
      const key = await loadPrivateKey(this.vaultId());
      if (key && (await getKeyFingerprint(key)) !== this.myFingerprint) {
        this.vaultReadFailed.set(true);
        return null;
      }
      this.vaultReadFailed.set(false);
      return key;
    } catch {
      this.vaultReadFailed.set(true);
      return null;
    }
  }

  async loadVault() {
    const me = this.me()!;
    if (!me.publicKey) {
      return;
    }
    this.myFingerprint = await getKeyFingerprint(me.publicKey);
    const key = await this.readMatchingKey();
    if (key) {
      this.privateKey = key;
      await this.openMessaging();
    }
  }

  // Un onglet suspendu peut avoir manqué la notification d’un autre onglet.
  @HostListener('window:pageshow')
  @HostListener('document:visibilitychange')
  @HostListener('window:focus')
  async resumeVault() {
    const account = this.me();
    if (
      document.hidden ||
      !this.ready() ||
      this.checkingVault ||
      this.busy() ||
      this.unlocked() ||
      !account?.publicKey ||
      this.resettingVault
    ) {
      return;
    }
    this.checkingVault = true;
    try {
      // Revalider la session avant d’ouvrir un écran qui a pu rester en veille.
      const current = await this.requestApi<Me>('/me');
      if (this.busy() || this.unlocked() || this.me() !== account || this.resettingVault) {
        return;
      }
      if (
        current.id !== account.id ||
        current.sessionId !== account.sessionId ||
        current.keyVersion !== account.keyVersion ||
        current.publicKey !== account.publicKey
      ) {
        location.reload();
        return;
      }
      const key = await this.readMatchingKey();
      if (!key || this.busy() || this.unlocked() || this.me() !== account || this.resettingVault) {
        return;
      }
      await this.executeAction(async () => {
        clearInterval(this.pairTimer);
        this.pairingKey = '';
        this.pairing = null;
        this.recoveryInput = '';
        this.privateKey = key;
        await this.openMessaging();
      });
    } catch {
      this.notice.set('Connexion interrompue. Réessayez dès que le réseau est disponible.');
    } finally {
      this.checkingVault = false;
    }
  }

  async generateAccountKeys() {
    const generatedKeys = await generateIdentityKeys(this.me()!.id);
    this.newPrivateKey = generatedKeys.privateKey;
    this.newPublicKey = generatedKeys.publicKey;
    this.generatedSecret = generateRecoverySecret();
    this.secretSaved = false;
  }

  async completeAccountSetup() {
    if (!this.secretSaved || !this.newPrivateKey) {
      throw new Error('Conservez votre secret de récupération avant de continuer.');
    }

    const keyBackup = await encryptPrivateKeyBackup(this.newPrivateKey, this.generatedSecret);
    await this.requestApi('/account/setup', 'POST', {
      handle: this.handle,
      displayName: this.displayName,
      publicKey: this.newPublicKey,
      keyBackup,
    });
    this.me.set(await this.requestApi('/me'));
    this.privateKey = this.newPrivateKey;
    await this.rememberVault();
    this.newPrivateKey = '';
    this.generatedSecret = '';
    this.myFingerprint = await getKeyFingerprint(this.me()!.publicKey);
    await this.openMessaging();
  }
  downloadSecret() {
    const blob = new Blob(
      [
        'Murmure — secret de récupération personnel\n\n' +
          this.generatedSecret +
          '\n\nÀ conserver hors de la messagerie. Ne le partagez pas.',
      ],
      { type: 'text/plain;charset=utf-8' },
    );

    const url = URL.createObjectURL(blob);

    const downloadLink = document.createElement('a');
    downloadLink.href = url;
    const identity = (this.me()?.handle || this.handle).replace(/[^a-zA-Z0-9._-]/g, '');
    downloadLink.download =
      ['murmure', location.hostname, identity, new Date().toISOString().slice(0, 10)].join('-') +
      '.txt';
    downloadLink.click();
    URL.revokeObjectURL(url);
  }

  async openRecoveryFile(input: HTMLInputElement) {
    const file = input.files?.[0];
    input.value = '';
    if (!file) {
      return;
    }
    if (file.size > 4096) {
      throw new Error('Choisissez le fichier texte téléchargé lors de la création du coffre.');
    }
    const lines = (await file.text()).split(/\r?\n/).map((line) => line.trim());
    const secrets = lines.filter((line) => /^(?:[a-f0-9]{8}-){7}[a-f0-9]{8}$/i.test(line));
    if (secrets.length !== 1) {
      throw new Error('Ce fichier ne contient pas un secret Murmure reconnaissable.');
    }
    await this.recoverAccountKey(secrets[0]);
  }

  async recoverAccountKey(secret = this.recoveryInput) {
    const account = this.me()!;
    this.recoveryInput = '';
    try {
      this.privateKey = await restorePrivateKey(account.keyBackup, secret, account.publicKey);
    } catch {
      throw new Error(
        'Ce secret n’a pas ouvert le coffre de @' +
          account.handle +
          '. Vérifiez le fichier ou autorisez ce navigateur depuis un appareil où vos messages sont accessibles.',
      );
    }
    await this.rememberVault();
    this.recoveryInput = '';
    await this.openMessaging();
  }

  async openMessaging() {
    this.unlocked.set(true);
    await this.refreshConversations();
    await this.connectRealtime();
    await this.renewSessionActivity();

    const handle = new URL(location.href).searchParams.get('contact');
    if (handle) {
      this.contact = handle;
      history.replaceState(null, '', location.pathname);
      await this.startConversation();
    }
    clearInterval(this.pulse);
    this.pulse = setInterval(() => {
      if (this.hub?.state === signalR.HubConnectionState.Connected) {
        void this.hub.invoke('Ping').catch(() => {});
      }

      if (document.visibilityState === 'visible') {
        void this.refreshConversations().catch(() => {});
      }
    }, 20000);
  }

  async renewSessionActivity() {
    if (
      !this.me() ||
      document.visibilityState !== 'visible' ||
      Date.now() - this.lastActivity < 60000
    ) {
      return;
    }
    this.lastActivity = Date.now();
    await this.requestApi('/activity', 'POST', {});
  }
  recordUserActivity() {
    void this.renewSessionActivity().catch(() => {});
  }

  @HostListener('document:visibilitychange')
  resumePresence() {
    if (!document.hidden && this.hub?.state === signalR.HubConnectionState.Connected) {
      void this.hub.invoke('Ping').catch(() => {});
      if (!this.call.active()) {
        void this.call.pending();
      }
    } else if (
      !document.hidden &&
      this.unlocked() &&
      this.hub?.state === signalR.HubConnectionState.Disconnected
    ) {
      void this.connectRealtime();
    }
  }
  async connectRealtime() {
    await this.hub?.stop();
    this.hub = new signalR.HubConnectionBuilder()
      .withUrl('/hubs/chat')
      .withStatefulReconnect()
      .withServerTimeout(120000)
      .withAutomaticReconnect()
      .configureLogging(signalR.LogLevel.None)
      .build();
    this.call.bind(this.hub);
    this.hub.on('Changed', async (event: { conversationId: string; messageId?: string }) => {
      try {
        await this.refreshConversations();

        if (event.messageId && this.selected()?.id !== event.conversationId) {
          const received = await this.requestApi<RecordMessage>(
            '/conversations/' + event.conversationId + '/messages/' + event.messageId,
          );
          if (received.senderId !== this.me()?.id && !received.deliveredAt) {
            await this.requestApi('/conversations/' + event.conversationId + '/receipts', 'POST', {
              messageIds: [received.id],
              read: false,
            });
          }
        }
        if (this.selected()?.id === event.conversationId) {
          const conversation = this.selected()!;

          if (conversation.changedFingerprint) {
            return;
          }
          if (event.messageId && conversation.status === 'Accepted') {
            const record = await this.requestApi<RecordMessage>(
              '/conversations/' + conversation.id + '/messages/' + event.messageId,
            );

            const decoded = await this.decryptMessage(record, conversation);

            if (this.selected()?.id === conversation.id) {
              const pane = document.querySelector('.messages');

              const nearBottom =
                !pane || pane.scrollHeight - pane.scrollTop - pane.clientHeight < 100;
              this.messages.update((currentMessages) => {
                const old = currentMessages.find((x) => x.id === record.id);

                return old && old.revision > record.revision
                  ? currentMessages
                  : [
                      ...currentMessages.filter((x) => x.id !== record.id),
                      this.preserveReceipts(decoded, old),
                    ].sort((downloadLink, b) => downloadLink.createdAt - b.createdAt);
              });

              if (nearBottom) {
                this.scrollBottom();
              }
            }
          } else {
            await this.loadMessages(false);
          }
        }

        if (this.notificationEnabled && document.visibilityState === 'hidden') {
          new Notification('Murmure', {
            body: 'Nouvelle activité',
            tag: 'murmure-activity',
            silent: true,
          });
        }
      } catch {
        this.notice.set('Synchronisation interrompue. Réessayez.');
      }
    });
    this.hub.on('CallsChanged', () => this.refreshConversations().catch(() => {}));
    this.hub.on('Typing', (event: any) => {
      if (this.selected()?.id !== event.conversationId || this.selected()?.status !== 'Accepted') {
        return;
      }
      this.typing.set(event.typing);
      clearTimeout(this.typingTimer);
      this.typingTimer = setTimeout(() => this.typing.set(false), 5000);
    });
    this.hub.on('Presence', (event: any) => {
      this.conversations.update((cs) =>
        cs.map((conversation) =>
          conversation.status === 'Accepted' && conversation.peer.id === event.userId
            ? { ...conversation, online: event.online }
            : conversation,
        ),
      );
    });
    this.hub.onreconnecting(() => this.connected.set(false));
    this.hub.onreconnected(async () => {
      this.connected.set(true);
      await this.refreshConversations();
      if (location.hash === '#activity') {
        history.replaceState(null, '', location.pathname + location.search);
        await this.openInvitation();
      }

      if (this.selected()) {
        // Merge the refreshed history: a retry may have completed while reconnecting.
        await this.loadMessages();
      }
    });
    this.hub.onclose(() => this.connected.set(false));

    try {
      await this.hub.start();
      this.connected.set(true);
      try {
        if (localStorage.getItem('murmure-call-consent') === this.me()?.id) {
          void this.pushSettings().catch(() => {});
        }
      } catch {
        /* Private browsing may disable storage. */
      }
      if (location.hash === '#activity') {
        history.replaceState(null, '', location.pathname + location.search);
        void this.openInvitation();
      } else {
        void this.call.pending();
      }
    } catch {
      this.connected.set(false);
      this.notice.set('Temps réel indisponible. Utilisez Actualiser pour réessayer.');
    }
  }

  async refreshConversations() {
    const owner = this.me()!.id;
    const conversations = await this.requestApi<Conversation[]>('/conversations');
    await Promise.all(
      conversations.map(async (conversation) => {
        if (conversation.peer.keyVersion > 0 && conversation.status === 'Accepted') {
          conversation.changedFingerprint = await changedFingerprint(
            owner,
            conversation.peer.id,
            conversation.peer.publicKey,
          );
        }
      }),
    );
    if (this.me()?.id !== owner) {
      return;
    }
    const ongoing = this.call.active();
    if (
      ongoing &&
      !conversations.some(
        (c) =>
          c.id === ongoing.contact.id &&
          c.status === 'Accepted' &&
          !c.changedFingerprint &&
          c.peer.publicKey === ongoing.contact.peer.publicKey,
      )
    ) {
      this.call.leave();
    }
    this.conversations.set(conversations.sort((a, b) => b.lastAt - a.lastAt));
    const selectedId = this.selected()?.id;
    if (selectedId) {
      const updated = this.conversations().find((conversation) => conversation.id === selectedId);
      const current = this.selected();
      if (
        !updated ||
        updated.peer.publicKey !== current?.peer.publicKey ||
        updated.changedFingerprint !== current?.changedFingerprint ||
        updated.status !== current?.status ||
        updated.requestedBy !== current?.requestedBy ||
        updated.blockedByMe !== current?.blockedByMe
      ) {
        this.selected.set(updated ?? null);
      }
      if (updated?.changedFingerprint) {
        this.peerFingerprint = updated.changedFingerprint;
        this.closeMessageMenu();
        this.messageInfo.set(null);
      }
      if (updated?.status === 'Accepted' && !updated.changedFingerprint) {
        void this.syncCalls(updated);
      }
      if (updated?.changedFingerprint || updated?.status !== 'Accepted') {
        this.clearConversationMedia();
        this.voiceRecorder?.reset();
        this.messages.set([]);
        this.clearCalls();
        this.typing.set(false);
        this.draft = '';
        this.quotes = [];
        this.editing = null;
      }
    }
  }

  async decideConversation(action: 'accept' | 'decline' | 'block') {
    const conversation = this.selected();
    if (!conversation) {
      return;
    }

    await this.requestApi('/conversations/' + conversation.id + '/decision', 'POST', { action });
    await this.refreshConversations();
    await this.loadMessages();
  }

  async requestExistingConversation() {
    const conversation = this.selected();
    if (!conversation) {
      return;
    }

    await this.requestApi('/conversations', 'POST', { handle: conversation.peer.handle });
    await this.refreshConversations();
  }

  conversationStatusLabel(conversation: Conversation): string {
    if (conversation.changedFingerprint) {
      return 'Clé modifiée · vérifier';
    }
    switch (conversation.status) {
      case 'Pending':
        return conversation.requestedBy === this.me()?.id ? 'Demande envoyée' : 'Demande reçue';
      case 'Declined':
        return 'Demande refusée';
      case 'Blocked':
        return conversation.blockedByMe ? 'Contact bloqué' : 'Conversation indisponible';
      case 'NotRequested':
        return 'Accord nécessaire';
      default:
        return '';
    }
  }

  async startConversation() {
    const handle = this.contact.trim().replace(/^@/, '').toLowerCase();

    const conversation = await this.requestApi('/conversations', 'POST', { handle });
    await this.refreshConversations();
    this.contact = '';
    await this.select(this.conversations().find((x) => x.id === conversation.id)!);
  }

  async select(conversation: Conversation) {
    this.showPeerProfile.set(false);
    this.clearConversationMedia();
    this.voiceRecorder?.reset();
    this.selected.set(conversation);
    this.messages.set([]);
    this.clearCalls();
    this.draft = '';
    this.quotes = [];
    this.editing = null;
    this.typing.set(false);
    if (conversation.changedFingerprint) {
      this.peerFingerprint = conversation.changedFingerprint;
      return;
    }
    this.peerFingerprint = await verifyContactKey(
      this.me()!.id,
      conversation.peer.id,
      conversation.peer.publicKey,
    );
    if (conversation.id !== this.selected()?.id) {
      return;
    }
    await Promise.all([this.loadMessages(), this.syncCalls(conversation)]);
    this.recordUserActivity();
  }

  async acceptChangedKey(conversation: Conversation) {
    if (!conversation.changedFingerprint || this.selected() !== conversation) {
      return;
    }
    await acceptContactKey(
      this.me()!.id,
      conversation.peer.id,
      conversation.peer.publicKey,
      conversation.changedFingerprint,
    );
    await this.refreshConversations();
    const current = this.selected();
    if (current?.id === conversation.id) {
      await this.select(current);
    }
  }

  private contactVersion(message: RecordMessage) {
    return (
      (message.senderId === this.me()?.id ? message.recipientVersion : message.senderVersion) ?? 0
    );
  }

  archived(message: RecordMessage) {
    return this.contactVersion(message) !== this.selected()?.peer.keyVersion;
  }

  private contactSigningKey(message: RecordMessage, conversation: Conversation) {
    const version = this.contactVersion(message);
    if (version === conversation.peer.keyVersion) {
      return conversation.peer.publicKey;
    }
    const key = conversation.previousKeys?.find((item) => item.version === version);
    if (!key) {
      throw new Error('Ancienne clé de signature indisponible.');
    }
    return key.publicKey;
  }

  async decryptMessage(messageRecord: RecordMessage, conversation: Conversation): Promise<Message> {
    if (messageRecord.deletedAt) {
      const audioUrl = this.audioUrls()[messageRecord.id];
      if (audioUrl) {
        URL.revokeObjectURL(audioUrl);
        this.audioUrls.update((urls) => {
          const remaining = { ...urls };
          delete remaining[messageRecord.id];
          return remaining;
        });
      }
      this.quotes = this.quotes.filter((quote) => quote.id !== messageRecord.id);
      if (this.editing?.id === messageRecord.id) this.cancelEdit();
      if (this.actionMessage()?.id === messageRecord.id) this.closeMessageMenu();
      return { ...messageRecord, text: 'Ce message a été supprimé', quotes: [] };
    }

    try {
      const sender =
        messageRecord.senderId === this.me()!.id
          ? this.me()!.publicKey
          : this.contactSigningKey(messageRecord, conversation);

      const decryptedPayload = validateMessage(
        await decryptAndVerifyPayload(messageRecord.ciphertext, this.privateKey, sender),
        messageRecord,
        this.me()!.id,
      );

      if (!decryptedPayload.participants.includes(conversation.peer.id)) {
        throw new Error();
      }

      const decryptedReactions: { userId: string; emoji: string }[] = [];
      for (const reaction of messageRecord.reactions ?? []) {
        if (![this.me()!.id, conversation.peer.id].includes(reaction.userId)) {
          continue;
        }
        try {
          const signer =
            reaction.userId === this.me()!.id
              ? this.me()!.publicKey
              : this.contactSigningKey(messageRecord, conversation);
          const payload = await decryptAndVerifyPayload(
            reaction.ciphertext,
            this.privateKey,
            signer,
          );
          if (
            payload.kind === 'reaction' &&
            payload.messageId === messageRecord.id &&
            payload.conversationId === conversation.id &&
            payload.userId === reaction.userId &&
            this.reactionEmojis.includes(payload.emoji)
          ) {
            decryptedReactions.push({ userId: reaction.userId, emoji: payload.emoji });
          }
        } catch {
          /* Ignore reactions whose signature cannot be verified. */
        }
      }
      return {
        ...messageRecord,
        decryptedReactions,
        text: decryptedPayload.text,
        quotes: decryptedPayload.quotes,
        audio: decryptedPayload.audio,
        attachment: decryptedPayload.attachment,
      };
    } catch {
      return {
        ...messageRecord,
        text: 'Message illisible ou signature non valide.',
        quotes: [],
        invalid: true,
      };
    }
  }

  async loadMessages(older = false) {
    const conversation = this.selected();

    if (!conversation || conversation.changedFingerprint || conversation.status !== 'Accepted') {
      return;
    }
    if (this.refreshing) {
      this.refreshRequested = true;
      return;
    }
    this.refreshing = true;

    try {
      const oldest = this.messages().filter((message) => !message.pending && !message.failed)[0]
        ?.createdAt;

      const records = await this.requestApi<RecordMessage[]>(
        '/conversations/' +
          conversation.id +
          '/messages' +
          (older && oldest ? '?before=' + oldest : ''),
      );

      const decoded = await Promise.all(
        records.map((response) => this.decryptMessage(response, conversation)),
      );

      if (this.selected()?.id !== conversation.id) {
        return;
      }
      let old = this.messages();

      if (
        !older &&
        records.length === 100 &&
        old.length &&
        Math.max(
          ...old
            .filter((message) => !message.pending && !message.failed)
            .map((message) => message.createdAt),
        ) < records[0].createdAt
      ) {
        old = old.filter((message) => message.pending || message.failed);
        this.hasOlder = true;
      }

      const map = new Map(old.map((message) => [message.id, message]));
      for (const message of decoded) {
        const previous = map.get(message.id);

        if (!previous || message.revision >= previous.revision) {
          map.set(message.id, this.preserveReceipts(message, previous));
        }
      }

      const pane = document.querySelector('.messages');

      const nearBottom = !pane || pane.scrollHeight - pane.scrollTop - pane.clientHeight < 100;
      this.messages.set(
        [...map.values()].sort((downloadLink, b) => downloadLink.createdAt - b.createdAt),
      );

      if (!older && (old.length === 0 || nearBottom)) {
        this.scrollBottom();
      }

      if (older || old.length === 0) {
        this.hasOlder = records.length === 100;
      }
    } finally {
      this.refreshing = false;
      this.changeDetector.markForCheck();
      if (this.refreshRequested) {
        this.refreshRequested = false;
        await this.loadMessages();
      }
    }
  }
  chooseQuote(message: Message) {
    if (
      this.archived(message) ||
      message.deletedAt ||
      message.invalid ||
      message.pending ||
      message.failed
    ) {
      return;
    }

    if (this.quotes.some((quote) => quote.id === message.id)) {
      this.quotes = this.quotes.filter((quote) => quote.id !== message.id);
    } else if (this.quotes.length < 5) {
      this.quotes = [
        ...this.quotes,
        {
          id: message.id,
          text: (
            message.text || (message.attachment?.kind === 'photo' ? 'Photo' : 'Document')
          ).slice(0, 500),
          senderId: message.senderId,
        },
      ];
    } else {
      this.notice.set('Vous pouvez répondre à cinq messages à la fois.');
    }
    this.changeDetector.markForCheck();
  }
  edit(message: Message) {
    if (
      message.audio ||
      message.attachment ||
      this.fileDraft() ||
      message.invalid ||
      message.pending ||
      message.failed
    ) {
      return;
    }
    this.editing = message;
    this.draft = message.text;
    this.quotes = [...message.quotes];
  }
  cancelEdit() {
    this.editing = null;
    this.draft = '';
    this.quotes = [];
  }

  async sendMessage(voice?: VoiceDraft) {
    if (this.ime || this.preparingFile()) {
      return;
    }
    const conversation = this.selected();

    const file = this.fileDraft();
    if (file && (voice || this.editing)) {
      return;
    }
    const text = voice ? 'Message vocal' : this.draft.trim();

    if (
      !conversation ||
      conversation.changedFingerprint ||
      conversation.status !== 'Accepted' ||
      (!text && !file)
    ) {
      return;
    }

    if (text.length > 4000) {
      throw new Error('Maximum : 4 000 caractères.');
    }
    await verifyContactKey(this.me()!.id, conversation.peer.id, conversation.peer.publicKey);

    const id = this.editing?.id ?? crypto.randomUUID();

    const revision = this.editing ? this.editing.revision + 1 : 1;
    let audio: Message['audio'];
    let audioCiphertext: string | undefined;
    if (voice) {
      const duration = await measureAudioDuration(voice.blob);
      audioCiphertext = await encryptAndSignPayload(
        {
          id,
          conversationId: conversation.id,
          senderId: this.me()!.id,
          bytes: await encodeFile(voice.blob),
        },
        this.privateKey,
        [this.me()!.publicKey, conversation.peer.publicKey],
      );
      audio = { mime: voice.blob.type, duration, hash: await fileHash(audioCiphertext) };
    }
    let attachment: Message['attachment'];
    let attachmentCiphertext: string | undefined;
    if (file) {
      attachmentCiphertext = await encryptAndSignPayload(
        {
          kind: 'attachment',
          id,
          conversationId: conversation.id,
          senderId: this.me()!.id,
          bytes: await encodeFile(file.blob),
        },
        this.privateKey,
        [this.me()!.publicKey, conversation.peer.publicKey],
      );
      attachment = {
        kind: file.kind,
        name: file.name,
        size: file.blob.size,
        hash: await fileHash(attachmentCiphertext),
      };
    }
    const payload = {
      attachment,
      audio,
      v: 1,
      id,
      conversationId: conversation.id,
      senderId: this.me()!.id,
      participants: [this.me()!.id, conversation.peer.id],
      revision,
      text,
      quotes: this.quotes,
    };

    const ciphertext = await encryptAndSignPayload(payload, this.privateKey, [
      this.me()!.publicKey,
      conversation.peer.publicKey,
    ]);

    const edit = this.editing;

    if (
      this.selected()?.id !== conversation.id ||
      this.selected()?.status !== 'Accepted' ||
      this.fileDraft() !== file
    ) {
      return;
    }
    const pending: Message = {
      attachment,
      attachmentCiphertext,
      senderVersion: this.me()!.keyVersion,
      recipientVersion: conversation.peer.keyVersion,
      id,
      conversationId: conversation.id,
      senderId: this.me()!.id,
      ciphertext,
      revision,
      createdAt: edit?.createdAt ?? Date.now(),
      editedAt: edit ? Date.now() : null,
      text,
      quotes: [...this.quotes],
      pending: true,
      audio,
      audioCiphertext,
    };
    this.messages.update((currentMessages) =>
      [...currentMessages.filter((message) => message.id !== id), pending].sort(
        (downloadLink, b) => downloadLink.createdAt - b.createdAt,
      ),
    );
    this.voiceRecorder?.reset();
    this.setFile(null);
    this.draft = '';
    this.quotes = [];
    this.editing = null;
    this.changeDetector.markForCheck();
    this.scrollBottom();

    try {
      const response = await this.requestApi<RecordMessage>(
        '/conversations/' + conversation.id + '/messages' + (edit ? '/' + id : ''),
        edit ? 'PUT' : 'POST',
        {
          id,
          ciphertext,
          revision,
          audioCiphertext,
          attachmentCiphertext,
          senderVersion: pending.senderVersion,
          recipientVersion: pending.recipientVersion,
        },
      );
      this.mergeMessage({
        ...pending,
        ...response,
        attachmentCiphertext: undefined,
        audioCiphertext: undefined,
        pending: false,
        failed: false,
      });
      await this.refreshConversations();
      this.recordUserActivity();
      void this.hub?.invoke('Typing', conversation.id, false).catch(() => {});
    } catch (error) {
      this.messages.update((currentMessages) =>
        currentMessages.map((message) =>
          message.id === id ? { ...message, pending: false, failed: true } : message,
        ),
      );
      throw error;
    }
  }

  async retryMessage(message: Message) {
    if (message.revision > 1) {
      await this.loadMessages();
      throw new Error('Rechargez puis modifiez à nouveau le message si nécessaire.');
    }

    const response = await this.requestApi<RecordMessage>(
      '/conversations/' + message.conversationId + '/messages',
      'POST',
      {
        id: message.id,
        senderVersion: message.senderVersion,
        recipientVersion: message.recipientVersion,
        ciphertext: message.ciphertext,
        revision: 1,
        audioCiphertext: message.audioCiphertext,
        attachmentCiphertext: message.attachmentCiphertext,
      },
    );
    this.mergeMessage({
      ...message,
      ...response,
      attachmentCiphertext: undefined,
      audioCiphertext: undefined,
      failed: false,
      pending: false,
    });
  }
  composing() {
    this.recordUserActivity();

    if (
      Date.now() - this.lastTyping > 2000 &&
      this.selected() &&
      this.hub?.state === signalR.HubConnectionState.Connected
    ) {
      this.lastTyping = Date.now();
      void this.hub.invoke('Typing', this.selected()!.id, true).catch(() => {});
    }
  }
  keydown(keyboardEvent: KeyboardEvent) {
    if (
      keyboardEvent.key === 'Enter' &&
      !keyboardEvent.shiftKey &&
      !this.viewport.handheld() &&
      !this.ime &&
      !keyboardEvent.isComposing &&
      keyboardEvent.keyCode !== 229
    ) {
      keyboardEvent.preventDefault();
      void this.executeAction(() => this.sendMessage());
    }
  }

  reminderEnabled = false;
  reminderHours = 2;
  reminderSubject = '';
  reminderBody = '';
  defaultReminderSubject = '';
  reminderSender = '';
  reminderFeedback = signal('');
  toggleReminders(enabled: boolean) {
    this.reminderFeedback.set('');
    this.reminderEnabled = enabled;
    const saved = this.me();
    if (enabled || !saved?.reminderEnabled) {
      return;
    }

    void this.executeAction(async () => {
      try {
        await this.requestApi('/me/reminders', 'PUT', {
          enabled: false,
          hours: saved.reminderHours,
          subject: saved.reminderSubject,
          body: saved.reminderBody,
        });
      } catch (error) {
        this.reminderEnabled = true;
        this.reminderFeedback.set('La désactivation a échoué. Réessayez.');
        throw error;
      }
      this.me.update((user) => user && { ...user, reminderEnabled: false });
      this.reminderFeedback.set('Rappel désactivé.');
    });
  }

  async saveReminders() {
    if (
      !Number.isInteger(this.reminderHours) ||
      this.reminderHours < 1 ||
      this.reminderHours > 72
    ) {
      this.reminderFeedback.set('Choisissez un nombre entier de 1 à 72.');
      return;
    }
    const enabled = this.reminderEnabled;
    const hours = this.reminderHours;
    const subject = this.reminderSubject.trim() || this.defaultReminderSubject;
    const body = this.reminderBody.trim();

    if (
      subject.length > 100 ||
      /[\x00-\x1f\x7f-\x9f\u2028\u2029]/u.test(subject) ||
      body.length > 500 ||
      /[\x00-\x08\x0b\x0c\x0e-\x1f\x7f-\x9f]/u.test(body)
    ) {
      this.reminderFeedback.set('Vérifiez le texte et la longueur de l’objet et du message.');
      return;
    }

    this.reminderFeedback.set('');
    await this.requestApi('/me/reminders', 'PUT', { enabled, hours, subject, body });
    this.reminderSubject = subject;
    this.reminderBody = body;
    this.me.update((user) =>
      user
        ? {
            ...user,
            reminderEnabled: enabled,
            reminderHours: hours,
            reminderSubject: subject,
            reminderBody: body,
          }
        : null,
    );
    this.reminderFeedback.set('Préférences enregistrées.');
  }
  async loadSettings() {
    void this.pushSettings().catch(() =>
      this.pushHelp.set('Impossible de vérifier les alertes. Réessayez après reconnexion.'),
    );
    const user = await this.requestApi<Me>('/me');
    this.me.set(user);
    this.reminderEnabled = user.reminderEnabled;
    this.reminderHours = user.reminderHours;
    this.reminderSubject = user.reminderSubject;
    this.reminderBody = user.reminderBody;
    this.defaultReminderSubject = user.defaultReminderSubject;
    this.reminderSender = user.reminderSender;
    this.reminderFeedback.set('');
    this.showSettings.set(true);
    this.sessions.set(await this.requestApi('/sessions'));
    this.pairs.set(await this.requestApi('/pairing'));
    for (const pairingRequest of this.pairs()) {
      this.pairFingerprints[pairingRequest.id] = await getKeyFingerprint(pairingRequest.publicKey);
    }
  }

  async revoke(id: string) {
    await this.requestApi('/sessions/' + id, 'DELETE');

    if (id === this.me()!.sessionId) {
      await this.finishLogout();
      return;
    }
    this.sessions.set(await this.requestApi('/sessions'));
  }

  async forgetBrowser() {
    if (
      !confirm(
        'Effacer la clé de ce compte sur ce navigateur et se déconnecter ? Pour retrouver vos messages, il faudra votre secret ou un autre appareil autorisé.',
      )
    ) {
      return;
    }
    await removePrivateKey(this.vaultId());
    await this.logout();
  }

  async logout() {
    await this.requestApi('/logout', 'POST', {});
    await this.finishLogout();
  }

  private async finishLogout() {
    // Fermer aussi les autres onglets. Seul l’oubli explicite efface la clé chiffrée.
    this.sessionChannel?.postMessage('session-changed');
    this.unlocked.set(false);
    this.privateKey = '';
    this.me.set(null);
    this.ready.set(false);
    location.reload();
  }

  async requestPair() {
    const key = await generateIdentityKeys('appareil-' + crypto.randomUUID());
    this.pairingKey = key.privateKey;
    this.pairingFingerprint = await getKeyFingerprint(key.publicKey);
    this.pairing = await this.requestApi('/pairing', 'POST', { publicKey: key.publicKey });
    clearInterval(this.pairTimer);
    this.pairTimer = setInterval(() => void this.pollPair(), 3000);
  }

  async pollPair() {
    if (!this.pairing) {
      return;
    }

    try {
      const pairingRequest = await this.requestApi<Pair>('/pairing/' + this.pairing.id);

      if (!pairingRequest.envelope) {
        return;
      }

      const payload = await decryptAndVerifyPayload(
        pairingRequest.envelope,
        this.pairingKey,
        this.me()!.publicKey,
      );

      if (
        payload.pairId !== pairingRequest.id ||
        payload.userId !== this.me()!.id ||
        typeof payload.privateKey !== 'string'
      ) {
        throw new Error('Transfert non valide.');
      }
      // Derive and verify public fingerprint from the received private key via a round trip.
      const probe = generateRecoverySecret();
      await restorePrivateKey(
        await encryptPrivateKeyBackup(payload.privateKey, probe),
        probe,
        this.me()!.publicKey,
      );
      this.privateKey = payload.privateKey;
      await this.rememberVault();
      clearInterval(this.pairTimer);
      await this.requestApi('/pairing/' + pairingRequest.id, 'DELETE');
      this.pairing = null;
      this.pairingKey = '';
      await this.openMessaging();
      this.changeDetector.markForCheck();
    } catch {
      clearInterval(this.pairTimer);
      this.pairing = null;
      this.pairingKey = '';
      this.notice.set('Transfert expiré ou non valide. Recommencez ou utilisez votre secret.');
    }
  }

  async approvePair(pairingRequest: Pair) {
    const keyFingerprint = await getKeyFingerprint(pairingRequest.publicKey);

    if (
      !confirm(
        'Comparez cette empreinte sur le nouvel appareil :\n\n' +
          keyFingerprint +
          '\n\nLes empreintes correspondent-elles exactement ?',
      )
    ) {
      return;
    }
    const envelope = await encryptAndSignPayload(
      { pairId: pairingRequest.id, userId: this.me()!.id, privateKey: this.privateKey },
      this.privateKey,
      [pairingRequest.publicKey],
    );
    await this.requestApi('/pairing/' + pairingRequest.id + '/approve', 'POST', { envelope });
    await this.loadSettings();
  }

  async enableNotifications() {
    if (!('Notification' in window)) {
      throw new Error('Notifications non disponibles dans ce navigateur.');
    }
    this.notificationEnabled = (await Notification.requestPermission()) === 'granted';
    this.notice.set(
      this.notificationEnabled
        ? 'Notifications génériques activées pendant que Murmure reste ouvert.'
        : 'Permission de notification non accordée.',
    );
  }

  async shareContactLink() {
    const link = location.origin + '/?contact=' + encodeURIComponent(this.me()!.handle);
    await navigator.clipboard.writeText(link);
    this.notice.set('Lien de contact copié.');
  }

  async refreshConversation() {
    await this.refreshConversations();

    if (this.selected()) {
      await this.loadMessages();
    }

    if (!this.connected()) {
      await this.connectRealtime();
    }
  }
  initials(name: string) {
    return name
      .split(' ')
      .map((x) => x[0] ?? '')
      .slice(0, 2)
      .join('')
      .toUpperCase();
  }

  // A slower response for the same message must not undo a receipt already seen.
  private preserveReceipts(message: Message, previous?: Message): Message {
    if (!previous || message.deletedAt) {
      return message;
    }
    return {
      ...message,
      deliveredAt: message.deliveredAt ?? previous.deliveredAt,
      readAt: message.readAt ?? previous.readAt,
      playedAt: message.playedAt ?? previous.playedAt,
    };
  }

  private mergeMessage(message: Message) {
    if (this.selected()?.id !== message.conversationId) {
      return;
    }
    this.messages.update((currentMessages) => {
      const old = currentMessages.find((x) => x.id === message.id);

      return old && old.revision > message.revision
        ? currentMessages
        : [
            ...currentMessages.filter((x) => x.id !== message.id),
            this.preserveReceipts(message, old),
          ].sort((downloadLink, b) => downloadLink.createdAt - b.createdAt);
    });
  }

  private scrollBottom() {
    setTimeout(() => {
      const pane = document.querySelector('.messages');

      if (pane) {
        pane.scrollTop = pane.scrollHeight;
      }
    }, 50);
  }
  peerOnline() {
    return (
      this.conversations().find((conversation) => conversation.id === this.selected()?.id)
        ?.online ?? false
    );
  }
}
