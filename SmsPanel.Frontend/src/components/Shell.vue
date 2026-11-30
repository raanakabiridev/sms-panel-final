<script setup>
import { ref } from "vue";
import { useRouter } from "vue-router";
import { ChevronLeft, LogOut, Menu, PanelRight, X } from "lucide-vue-next";
import { groups, labels, modules } from "../services/navigation";
import { logout, session } from "../services/api";
import Brand from "./Brand.vue";
const router = useRouter();
const open = ref(false);
const error = ref("");
async function signOut() {
  try {
    await logout();
    await router.replace("/login");
  } catch (e) {
    error.value = e.message;
  }
}
</script>
<template>
  <div class="shell">
    <button
      v-if="open"
      class="sidebar-cover"
      aria-label="بستن منو"
      @click="open = false"
    ></button>
    <aside class="sidebar" :class="{ open }">
      <div class="sidebar-brand">
        <Brand /><button
          class="icon close-nav"
          aria-label="بستن منو"
          @click="open = false"
        >
          <X :size="19" />
        </button>
      </div>
      <nav aria-label="منوی سامانه">
        <section v-for="group in groups" :key="group.title">
          <template
            v-if="group.title !== 'مدیریت' || session.user.role === 'Admin'"
          >
            <h2>{{ group.title }}</h2>
            <RouterLink
              v-for="[key, title, icon] in group.links"
              :key="key"
              :to="{ name: key }"
              @click="open = false"
            >
              <component :is="icon" :size="17" /><span>{{ title }}</span>
            </RouterLink>
          </template>
        </section>
      </nav>
      <div class="sidebar-footer">
        <PanelRight :size="17" /> پنل سازمانی پیامک
      </div>
    </aside>
    <div class="workspace">
      <header class="topbar">
        <div class="breadcrumbs">
          <button
            class="icon open-nav"
            aria-label="باز کردن منو"
            @click="open = true"
          >
            <Menu :size="22" />
          </button>
          <span>سامانه پیامک</span><ChevronLeft :size="15" /><strong>{{
            modules[$route.name]?.title
          }}</strong>
        </div>
        <div class="account">
          <span class="avatar">{{ session.user.name[0] }}</span>
          <div>
            <b>{{ session.user.name }}</b
            ><small>{{ labels[session.user.role] }}</small>
          </div>
          <button class="icon" title="خروج" aria-label="خروج" @click="signOut">
            <LogOut :size="19" />
          </button>
        </div>
      </header>
      <main class="content">
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <slot />
      </main>
    </div>
  </div>
</template>
