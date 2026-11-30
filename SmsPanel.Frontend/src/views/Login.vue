<script setup>
import { ref } from "vue";
import { useRoute, useRouter } from "vue-router";
import {
  ArrowLeft,
  ArrowRight,
  LockKeyhole,
  MessageSquareText,
  Phone,
} from "lucide-vue-next";
import { api, session } from "../services/api";
import { modules } from "../services/navigation";
import Brand from "../components/Brand.vue";
const router = useRouter();
const route = useRoute();
const phone = ref(""),
  code = ref(""),
  step = ref(1),
  busy = ref(false),
  error = ref("");
const digits = (value) =>
  value.replace(/[۰-۹٠-٩]/g, (ch) => String(ch.charCodeAt(0) % 16));
async function submit() {
  busy.value = true;
  error.value = "";
  try {
    const mobile = digits(phone.value).trim();
    if (!/^09[0-9]{9}$/.test(mobile))
      throw new Error("شماره موبایل را با ۰۹ و در ۱۱ رقم وارد کنید.");
    if (step.value === 1) {
      await api("/auth/otp", { method: "POST", body: { phone: mobile } });
      step.value = 2;
    } else {
      const password = digits(code.value).trim();
      if (!/^[0-9]{6}$/.test(password))
        throw new Error("کد ورود باید ۶ رقم باشد.");
      Object.assign(
        session,
        await api("/auth/verify", {
          method: "POST",
          body: { phone: mobile, code: password },
        }),
      );
      const next = route.query.next;
      await router.replace({
        name:
          typeof next === "string" && Object.hasOwn(modules, next)
            ? next
            : "dashboard",
      });
    }
  } catch (e) {
    error.value = e.message;
  } finally {
    busy.value = false;
  }
}
</script>
<template>
  <main class="login">
    <section class="login-form">
      <Brand />
      <form @submit.prevent="submit">
        <div class="feature-icon"><LockKeyhole :size="23" /></div>
        <h1>ورود به پنل پیامک</h1>
        <p class="muted">
          {{
            step === 1
              ? "برای دریافت کد ورود، شماره موبایل سازمانی خود را وارد کنید."
              : "کد یک‌بارمصرف ارسال‌شده به شماره شما را وارد کنید."
          }}
        </p>
        <label v-if="step === 1"
          >شماره موبایل
          <div class="input-icon">
            <Phone :size="18" /><input
              v-model="phone"
              dir="ltr"
              inputmode="tel"
              autocomplete="tel"
              maxlength="11"
              placeholder="0912 000 0000"
              required
            />
          </div>
        </label>
        <label v-else
          >کد یک‌بارمصرف
          <div class="input-icon">
            <LockKeyhole :size="18" /><input
              v-model="code"
              dir="ltr"
              inputmode="numeric"
              autocomplete="one-time-code"
              maxlength="6"
              placeholder="000000"
              required
            />
          </div>
        </label>
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <button class="primary wide" :disabled="busy">
          {{
            busy
              ? "در حال بررسی…"
              : step === 1
                ? "دریافت کد ورود"
                : "ورود به سامانه"
          }}<ArrowLeft :size="18" />
        </button>
        <button
          v-if="step === 2"
          class="plain"
          type="button"
          @click="
            step = 1;
            error = '';
            code = '';
          "
        >
          <ArrowRight :size="16" /> ویرایش شماره یا دریافت دوباره کد
        </button>
      </form>
      <small class="muted">سامانه داخلی چرم مشهد</small>
    </section>
    <section class="login-visual">
      <div class="visual-rings" aria-hidden="true"></div>
      <div class="visual-content">
        <span class="visual-icon"
          ><MessageSquareText :size="38" :stroke-width="1.5"
        /></span>
        <h2>سامانه یکپارچه<br />پیامک سازمانی</h2>
        <p>برنامه‌ریزی ارسال، مدیریت مخاطبین و پیگیری پیامک‌های چرم مشهد</p>
      </div>
    </section>
  </main>
</template>
