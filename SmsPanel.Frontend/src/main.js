import { createApp } from "vue";
import { createRouter, createWebHistory } from "vue-router";
import "@fontsource-variable/vazirmatn";
import "./theme.css";
import App from "./App.vue";
import Login from "./views/Login.vue";
import Dashboard from "./views/Dashboard.vue";
import Module from "./views/Module.vue";
import Direct from "./views/Direct.vue";
import { modules } from "./services/navigation";
import { refresh, session } from "./services/api";

const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: "/", redirect: "/dashboard" },
    { path: "/login", name: "login", component: Login, meta: { public: true } },
    ...Object.keys(modules).map((name) => ({
      path: "/" + name,
      name,
      component:
        name === "dashboard" ? Dashboard : name === "direct" ? Direct : Module,
    })),
    { path: "/:catchAll(.*)", redirect: "/" },
  ],
});
let initialized = false;
router.beforeEach(async (to) => {
  if (!initialized) {
    await refresh();
    initialized = true;
  }
  if (!to.meta.public && !session.user)
    return { name: "login", query: { next: to.name } };
  if (to.name === "login" && session.user) return { name: "dashboard" };
  if (to.name === "users" && session.user?.role !== "Admin")
    return { name: "dashboard" };
});
createApp(App).use(router).mount("#app");
