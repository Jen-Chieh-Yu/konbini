export interface ProductDTO {
  id: number
  type: number
  name: string
  price: number
  imageUrl?: string
  /** 庫存件數，0 表示售完 */
  stock: number
}

/** 後台的商品一覽；下架的商品也列出 */
export interface AdminProductDTO {
  id: number
  type: number
  name: string
  price: number
  /** 庫存件數，0 表示售完 */
  stock: number
  /** 是否上架；下架的商品前台看不到、不能下單 */
  isListed: boolean
  /** 最後異動時間（ISO 8601、UTC）；下單、取消訂單、調整庫存與上下架都會更新 */
  modifiedAt: string
}

/** 後台調整庫存：增減的件數，補貨為正、盤點報廢為負 */
export interface AdjustStockRequestDTO {
  delta: number
}

export interface ProductDetailDTO {
  product: ProductDTO
  relevantProducts: ProductDTO[]
}
