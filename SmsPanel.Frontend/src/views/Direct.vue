<script setup>
import { reactive, ref, watch } from "vue";
import { Send } from "lucide-vue-next";
import { api, list, session } from "../services/api";
import { fa } from "../services/navigation";
import DepartmentField from "../components/DepartmentField.vue";
const form = reactive({
  departmentId: session.user.departmentId,
  providerId: null,
  messageTypeId: null,
  phone: "",
  text: "",
});
const providers = ref([]),
  types = ref([]),
  busy = ref(false),
  error = ref(""),
  queued = ref(null);
let key = crypto.randomUUID(),
  lastBody;
watch(
  () => form.departmentId,
  async (departmentId) => {
    form.providerId = null;
    form.messageTypeId = null;
    try {
      const [a, b] = await Promise.all([
        list("providers", { departmentId, limit: 100 }),
        list("message-types", { departmentId, limit: 100 }),
      ]);
      if (form.departmentId !== departmentId) return;
      providers.value = a.items.filter((x) => x.active && x.details.configured);
      types.value = b.items.filter(
        (x) => x.active && x.details.nature === "Transactional",
      );
    } catch (e) {
      error.value = e.message;
    }
  },
  { immediate: true },
);
async function send() {
  busy.value = true;
  error.value = "";
  queued.value = null;
  try {
    const payload = JSON.stringify(form);
    if (payload !== lastBody) {
      key = crypto.randomUUID();
      lastBody = payload;
    }
    queued.value = (
      await api("/messages/send", {
        method: "POST",
        body: form,
        headers: { "Idempotency-Key": key },
      })
    ).id;
    form.phone = "";
    form.text = "";
  } catch (e) {
    error.value = e.message;
  } finally {
    busy.value = false;
  }
}
</script>
<template>
  <div class="page-heading">
    <div>
      <div class="eyebrow"><Send :size="17" /> عملیات پیامکی</div>
      <h1>ارسال تکی</h1>
    </div>
  </div>
  <section class="card editor">
    <p v-if="session.user.role === 'Viewer'" class="error inset">
      به ارسال پیامک دسترسی ندارید.
    </p>
    <form v-else class="editor-body" @submit.prevent="send">
      <div class="form-grid">
        <DepartmentField v-model="form.departmentId" />
        <label
          >نوع پیامک<select v-model="form.messageTypeId" required>
            <option value="" disabled>انتخاب کنید</option>
            <option v-for="x in types" :key="x.id" :value="x.id">
              {{ x.title }}
            </option>
          </select></label
        >
        <label
          >پروایدر<select v-model="form.providerId" required>
            <option value="" disabled>انتخاب کنید</option>
            <option v-for="x in providers" :key="x.id" :value="x.id">
              {{ x.title }}
            </option>
          </select></label
        >
        <label
          >شماره موبایل<input
            v-model.trim="form.phone"
            dir="ltr"
            inputmode="tel"
            pattern="09[0-9]{9}"
            required
        /></label>
      </div>
      <label
        >متن پیامک<textarea
          v-model="form.text"
          rows="5"
          required
          maxlength="1600"
        ></textarea>
      </label>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <p v-if="queued" class="success" role="status">
        پیامک {{ fa(queued) }} در صف ارسال ثبت شد.
      </p>
      <div class="actions">
        <button
          class="primary"
          :disabled="busy || !form.providerId || !form.messageTypeId"
        >
          <Send :size="17" /> {{ busy ? "در حال ثبت…" : "ثبت در صف ارسال" }}
        </button>
      </div>
    </form>
  </section>
</template>
