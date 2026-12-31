export type Id = string;

export type PresenceState = 'online' | 'active' | 'offline';
export type StatusName = 'join me' | 'active' | 'ask me' | 'busy';
export type DeveloperType = 'none' | 'moderator' | 'internal';

export interface User {
  id: Id;
  displayName: string;
  bio: string;
  bioLinks: string[];
  tags: string[];
  status: StatusName | 'offline';
  statusDescription: string;
  state: PresenceState;
  developerType: DeveloperType;
  userIcon: string;
  currentAvatarImageUrl: string;
  currentAvatarThumbnailImageUrl: string;
  date_joined: string;
  isFriend: boolean;
  location: string;
}

export interface CurrentUser extends User {
  currentAvatar: Id;
  allowAvatarCopying: boolean;
}

export interface Build {
  id: Id;
  platform: 'standalonewindows' | 'android';
  unityVersion: string;
  created_at: string;
}

interface Content {
  id: Id;
  name: string;
  description: string;
  authorId: Id;
  authorName: string;
  imageUrl: string;
  thumbnailImageUrl: string;
  tags: string[];
  releaseStatus: 'public' | 'private' | 'hidden';
  version: number;
  created_at: string;
  updated_at: string;
  unityPackages: Build[];
}

export interface Avatar extends Content {
  pendingUpload?: boolean;
}

export interface World extends Content {
  capacity: number;
  occupants: number;
  favorites: number;
  publicationDate: string;
}

export interface WorldDetails extends World {
  instances: [id: string, people: number][];
}

export interface Instance {
  id: string;
  instanceId: string;
  name: string;
  worldId: Id;
  type: 'public' | 'hidden' | 'friends' | 'private';
  region: string;
  capacity: number;
  n_users: number;
  users: User[];
}

export type NotificationType =
  | 'friendRequest'
  | 'invite'
  | 'requestInvite'
  | 'inviteResponse'
  | 'requestInviteResponse';

export interface Notification {
  id: Id;
  type: NotificationType;
  senderUserId: Id;
  senderUsername: string;
  message: string;
  details: string | Record<string, unknown>;
  created_at: string;
}

export interface FriendStatus {
  isFriend: boolean;
  outgoingRequest: boolean;
  incomingRequest: boolean;
}

export interface Moderation {
  id: Id;
  type: string;
  targetUserId: Id;
  targetDisplayName: string;
  created: string;
}

export interface Group {
  id: Id;
  name: string;
  shortCode: string;
  description: string;
  ownerId: Id;
  ownerDisplayName: string;
  memberCount: number;
  createdAt: string;
  membershipStatus: 'member' | 'inactive';
  isRepresenting: boolean;
}

export interface Favorite {
  id: Id;
  favoriteId: Id;
}

export interface DeviceKey {
  id: Id;
  name: string;
  used: string;
}

export interface Ban {
  id: Id;
  displayName: string;
  reason: string;
  by: string;
  at: string;
}

export interface UploadLimits {
  usedBytes: number;
  maxBytes: number;
  maxAvatarBytes: number;
  maxWorldBytes: number;
  allowed: boolean;
  unityVersion: string;
}

export interface FileRecord {
  id: Id;
  versions: { version: number; file?: { url: string } }[];
}

export interface ServerInfo {
  name: string;
  players: number;
  registration: boolean;
}
