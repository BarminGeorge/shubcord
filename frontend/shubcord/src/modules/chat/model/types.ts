export type ChatViewMode = 'chat' | 'journal';

export type MessageStatus = 'sending' | 'queued' | 'failed' | 'sent';

export type LogType = 'srv' | 'ch' | 'inv' | 'in' | 'out' | 'del' | 'ed';

export interface Channel {
  id: string;
  name: string;
  unread?: number;
}

export interface Server {
  id: string;
  name: string;
  img: string | null;
  code: string;
  owner: string;
  members: string[];
  open: boolean;
  channels: Channel[];
}

export interface ChatMessage {
  id: string;
  u: string;
  t: string;
  x: string;
  st?: MessageStatus;
  del?: boolean;
  ed?: boolean;
  fresh?: boolean;
}

export interface LogEntry {
  id: string;
  t: string;
  ty: LogType;
  who: string;
  x: string;
}

export interface UserProfile {
  name: string;
  img: string | null;
}

export type DialogType =
  | 'createServer'
  | 'join'
  | 'invite'
  | 'createChannel'
  | 'deleteMsg'
  | 'leave';

export interface DialogState {
  type: DialogType;
  sid?: string;
  mid?: string;
  val?: string;
  err?: string | null;
}

export interface ToastItem {
  id: string;
  ic: string;
  cls: 'ok' | 'err' | 'inf';
  text: string;
  actLabel?: string;
  onAction?: () => void;
}
