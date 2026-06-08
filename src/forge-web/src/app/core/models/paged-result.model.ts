// Aligné sur Forge.Application.DTOs.PagedResult<T>
// record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
// TotalPages est calculé côté backend et inclus dans la réponse JSON.
export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}
