export interface Person {
  id: string;
  handle: string;
  displayName: string;
  publicKey: string;
  keyVersion: number;
}
export interface Me extends Person {
  reminderHours: number;
  reminderSubject: string;
  reminderBody: string;
  defaultReminderSubject: string;
  reminderSender: string;
  reminderEnabled: boolean;
  keyBackup: string;
  backupAt: number;
  sessionId: string;
  localMode: boolean;
}
export interface CallRecord {
  id: string;
  createdAt: number;
  outgoing: boolean;
  video: boolean;
  durationSeconds: number;
  outcome: 'completed' | 'missed' | 'declined' | 'failed';
  unseen: boolean;
}
export interface Conversation {
  missedCallCount: number;
  lastCallAt: number | null;
  unreadCount: number;
  status: 'NotRequested' | 'Pending' | 'Accepted' | 'Declined' | 'Blocked';
  requestedBy: string;
  blockedByMe: boolean;
  id: string;
  peer: Person;
  changedFingerprint?: string;
  previousKeys?: { version: number; publicKey: string }[];
  online: boolean;
  lastAt: number;
}
export interface Quote {
  id: string;
  text: string;
  senderId: string;
}
export interface RecordMessage {
  id: string;
  conversationId: string;
  senderVersion?: number;
  recipientVersion?: number;
  senderId: string;
  ciphertext: string;
  revision: number;
  createdAt: number;
  editedAt: number | null;
  deletedAt?: number | null;
  deliveredAt?: number | null;
  readAt?: number | null;
  playedAt?: number | null;
  attachmentBytes?: number;
  audioBytes?: number;
  reactions?: { messageId: string; userId: string; ciphertext: string }[];
}
export interface Attachment {
  kind: 'photo' | 'document';
  name: string;
  size: number;
  hash: string;
}
export interface Message extends RecordMessage {
  text: string;
  quotes: Quote[];
  invalid?: boolean;
  pending?: boolean;
  failed?: boolean;
  audio?: { mime: string; duration: number; hash: string };
  attachment?: Attachment;
  attachmentCiphertext?: string;
  audioCiphertext?: string;
  decryptedReactions?: { userId: string; emoji: string }[];
}
export interface Pair {
  id: string;
  userId: string;
  sessionId: string;
  publicKey: string;
  envelope: string;
  expiresAt: number;
}
