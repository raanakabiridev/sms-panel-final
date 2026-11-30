<script setup>
import { computed, ref, watch } from "vue";
import { Play } from "lucide-vue-next";
import { api } from "../services/api";
const props = defineProps({
  sql: String,
  departmentId: Number,
  phoneColumn: String,
});
const parameters = defineModel({ default: () => ({}) });
const emit = defineEmits(["preview"]);
const result = ref(null),
  busy = ref(false),
  error = ref("");
const names = computed(() => [
  ...new Set(
    [...String(props.sql || "").matchAll(/(?<!@)@([a-zA-Z_]\w*)/g)].map(
      (x) => x[1],
    ),
  ),
]);
function invalidate() {
  result.value = null;
  emit("preview", []);
}
watch(() => [props.sql, props.departmentId], invalidate);
function change(key, raw) {
  parameters.value = {
    ...parameters.value,
    [key]: raw !== "" && /^-?\d+(\.\d+)?$/.test(raw) ? Number(raw) : raw,
  };
  invalidate();
}
async function preview() {
  busy.value = true;
  error.value = "";
  try {
    const sql = props.sql,
      departmentId = props.departmentId;
    const values = Object.fromEntries(
      names.value.map((name) => [name, parameters.value[name] ?? ""]),
    );
    const data = await api("/audiences/preview", {
      method: "POST",
      body: { sql, departmentId, parameters: values },
    });
    if (sql !== props.sql || departmentId !== props.departmentId) return;
    parameters.value = values;
    result.value = data;
    emit("preview", data.columns);
    if (!data.rows.length) error.value = "کوئری نتیجه‌ای برنگرداند.";
  } catch (e) {
    error.value = e.message;
  } finally {
    busy.value = false;
  }
}
</script>
<template>
  <section class="subpanel">
    <h3>پیش‌نمایش کوئری</h3>
    <div v-if="names.length" class="form-grid">
      <label v-for="name in names" :key="name"
        ><span dir="ltr">@{{ name }}</span
        ><input
          dir="ltr"
          :value="parameters[name]"
          :disabled="busy"
          @input="change(name, $event.target.value)"
      /></label>
    </div>
    <button
      class="secondary"
      type="button"
      :disabled="busy || !sql?.trim()"
      @click="preview"
    >
      <Play :size="16" /> {{ busy ? "در حال اجرا…" : "مشاهده نتایج" }}
    </button>
    <p v-if="error" class="error" role="alert">{{ error }}</p>
    <div v-if="result?.rows.length" class="table-wrap preview-table">
      <table>
        <thead>
          <tr>
            <th v-for="column in result.columns" :key="column">{{ column }}</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="(row, i) in result.rows" :key="i">
            <td v-for="column in result.columns" :key="column">
              {{
                column === phoneColumn || /phone|mobile|telephone/i.test(column)
                  ? "••••" + String(row[column] ?? "").slice(-4)
                  : row[column]
              }}
            </td>
          </tr>
        </tbody>
      </table>
    </div>
  </section>
</template>
