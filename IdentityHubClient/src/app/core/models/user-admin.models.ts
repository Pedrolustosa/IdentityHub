export interface UserListItem {
  id: string;
  fullName: string;
  email: string;
  phoneNumber: string | null;
  roles: string[];
  isActive: boolean;
  hasAvatar: boolean;
  avatarVersion: number | null;
  twoFactorEnabled: boolean;
}

export interface CreateUserRequest {
  fullName: string;
  email: string;
  phoneNumber: string | null;
  password: string;
  roles: string[];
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
  role: string | null;
  isActive: boolean | null;
  page: number;
  pageSize: number;
}
