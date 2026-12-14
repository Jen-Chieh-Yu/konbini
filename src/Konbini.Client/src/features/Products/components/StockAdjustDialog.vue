<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { isAxiosError } from 'axios'
import { ProductService } from '../api/services/ProductService'
import type { AdminProductDTO } from '../api/interfaces/ProductDTO'

/** 與後端 Product.MaxStock 一致：調整後的件數在 0 到這個數字之間，一次增減也不超過這個數字 */
const MAX_STOCK = 999

const open = defineModel<boolean>({ required: true })
/** 父層從列表取出的那一列；列表重新載入後跟著換成最新的件數 */
const props = defineProps<{ product: AdminProductDTO | null }>()
const emit = defineEmits<{
  /** 調整成功，帶回調整後的那一列 */
  adjusted: [product: AdminProductDTO]
  /** 調整失敗（件數可能已經變了），請父層重新載入列表 */
  stale: []
}>()

const delta = ref<number | undefined>(0)
const submitting = ref(false)
const error = ref('')

// 輸入框的範圍：調整後落在 0–999，一次增減不超過 999。庫存被別人改掉時仍由後端判斷，回 409
const min = computed(() => Math.max(-MAX_STOCK, -(props.product?.stock ?? 0)))
const max = computed(() => Math.min(MAX_STOCK, MAX_STOCK - (props.product?.stock ?? 0)))
const after = computed(() => (props.product?.stock ?? 0) + (delta.value ?? 0))
const canSubmit = computed(() => !!props.product && !!delta.value && !submitting.value)

// 每次打開都從 0 開始，不留上一次的數字與錯誤
watch(open, (value) => {
  if (value) {
    delta.value = 0
    error.value = ''
  }
})

// 件數變了（調整成功、409 後重新載入）就把增減件數歸零：留著原本的數字的話，
// 「調整後」會算出超出範圍的值（例：990 → 1010），對話框關閉的動畫中也會閃出錯的數字
watch(
  () => props.product?.stock,
  () => {
    delta.value = 0
  },
)

async function submit() {
  if (!props.product || !delta.value) return
  submitting.value = true
  error.value = ''
  try {
    const updated = await ProductService.adjustStock(props.product.id, delta.value)
    emit('adjusted', updated)
    open.value = false
  } catch (e) {
    // 400、404、409 顯示後端的訊息（409 會帶出目前的件數）；連不到伺服器時請使用者稍後再試
    const errors = isAxiosError<{ errors?: Record<string, string> }>(e)
      ? e.response?.data?.errors
      : undefined
    error.value = errors?.delta ?? errors?.general ?? '調整失敗，請稍後再試'
    emit('stale')
  } finally {
    submitting.value = false
  }
}
</script>

<template>
  <el-dialog v-model="open" title="調整庫存" width="min(420px, 92vw)" align-center>
    <template v-if="product">
      <p class="name">{{ product.name }}</p>
      <p class="hint">
        補貨輸入正數，盤點報廢輸入負數。調整後的庫存要在 0 到 {{ MAX_STOCK }} 件之間。
      </p>

      <el-form label-position="top" @submit.prevent="submit">
        <el-form-item label="增減件數" :error="error">
          <el-input-number
            v-model="delta"
            :min="min"
            :max="max"
            :step="1"
            step-strictly
            :disabled="submitting"
            aria-describedby="stock-adjust-result"
          />
        </el-form-item>
      </el-form>

      <p id="stock-adjust-result" class="result" aria-live="polite">
        目前 <span class="kb-num">{{ product.stock }}</span> 件 → 調整後
        <strong class="kb-num">{{ after }}</strong> 件
      </p>
    </template>

    <template #footer>
      <el-button @click="open = false">取消</el-button>
      <el-button type="primary" :disabled="!canSubmit" :loading="submitting" @click="submit">
        {{ submitting ? '調整中' : '確認調整' }}
      </el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.name {
  margin: 0 0 0.25rem;
  font-weight: 700;
}
.hint {
  margin: 0 0 1rem;
  font-size: 0.85rem;
  color: var(--kb-muted);
}
.result {
  margin: 0;
}
</style>
