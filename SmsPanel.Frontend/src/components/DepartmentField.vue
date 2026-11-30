<script setup>
import { onMounted, ref } from "vue";
import { list, session } from "../services/api";
const model = defineModel();
defineProps({ disabled: Boolean, all: Boolean });
const entries = ref([]),
  error = ref("");
onMounted(async () => {
  try {
    let before;
    do {
      const page = await list("departments", { limit: 100, before });
      entries.value.push(...page.items);
      before = page.next;
    } while (before);
  } catch (e) {
    error.value = e.message;
  }
});
</script>
<template>
  <label
    >دپارتمان
    <select
      v-model="model"
      :disabled="disabled || session.user.role !== 'Admin'"
    >
      <option v-if="all" :value="null">همه دپارتمان‌ها</option>
      <option v-for="item in entries" :key="item.id" :value="item.id">
        {{ item.title }}
      </option>
    </select>
    <span v-if="error" class="error">{{ error }}</span>
  </label>
</template>
