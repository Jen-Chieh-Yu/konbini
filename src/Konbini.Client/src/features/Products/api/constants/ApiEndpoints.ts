export const ProductApi = {
  list: '/api/products',
  detail: (id: number) => `/api/products/${id}`,
  /** 後台：只有管理員能呼叫，其他人回 403 */
  adminList: '/api/admin/products',
  /** 後台：調整庫存（POST，body 是增減量） */
  adminStockAdjustments: (id: number) => `/api/admin/products/${id}/stock-adjustments`,
  /** 後台：PUT 上架、DELETE 下架 */
  adminListing: (id: number) => `/api/admin/products/${id}/listing`,
} as const
