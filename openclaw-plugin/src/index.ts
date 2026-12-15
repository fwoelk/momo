// Gateway plugin for XR Claw (ADR 0014, ADR 0021): registers direct-only tools (report_user, report_emotion, look and the four
// shared workspace tools) and gateway-authenticated HTTP routes for workspace manifest sync, silent close, file serving and looks.
import { definePluginEntry } from "openclaw/plugin-sdk/plugin-entry";
import { registerXrClawPlugin, type PluginApiLike } from "./register.js";

export default definePluginEntry({
  id: "xrclaw",
  name: "XR Claw",
  description: "Tools and HTTP routes for the xrclaw agent and XR Claw shared workspace (ADR 0014, ADR 0021).",
  register(api) {
    registerXrClawPlugin(api as unknown as PluginApiLike);
  },
});
