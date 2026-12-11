import { RoleName } from './auth.models';

export interface UserListItem {
  id: string;
  fullName: string;
  email: string;
  phoneNumber: string | null;
  roles: string[];
  isActive: boolean;
  hasAvatar: boolean;
  avatarVersion: number | null;
}

export interface PagedResponse<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface UserListFilter {
  search: string;
  role: RoleName | null;
  isActive: boolean | null;
  page: number;
  pageSize: number;
}
