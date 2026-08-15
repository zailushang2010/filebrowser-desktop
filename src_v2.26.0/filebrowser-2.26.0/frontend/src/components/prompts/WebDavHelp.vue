<template>
  <div class="card floating help webdav-help" style="max-width: 540px; width: 90%;">
    <div class="card-title" style="border-bottom: 1px solid rgba(0,0,0,0.08); padding-bottom: 0.8em; margin-bottom: 1em;">
      <h2 style="display: flex; align-items: center; gap: 8px; color: #6f42c1; font-size: 1.3em;">
        <i class="material-icons">dns</i>
        WebDAV 本地挂载与共享指南
      </h2>
    </div>

    <div class="card-content" style="max-height: 68vh; overflow-y: auto;">
      <!-- 动态 WebDAV URL 展板 -->
      <div style="background: #f8f9fa; border: 1px solid #e9ecef; border-radius: 6px; padding: 12px; margin-bottom: 15px;">
        <label style="font-weight: bold; font-size: 0.95em; color: #495057; display: block; margin-bottom: 6px;">
          当前网盘 WebDAV 连接地址：
        </label>
        <div style="display: flex; gap: 8px;">
          <input
            type="text"
            readonly
            :value="webdavUrl"
            style="flex: 1; padding: 6px 10px; border: 1px solid #ced4da; border-radius: 4px; font-family: monospace; font-size: 0.9em; background: #fff;"
          />
          <button
            @click="copyText(webdavUrl, 'WebDAV 地址已复制到剪贴板！')"
            class="button button--flat"
            style="background: #007bff; color: #fff; border-radius: 4px; padding: 6px 12px; font-size: 0.85em;"
          >
            复制地址
          </button>
        </div>
      </div>

      <!-- 一键 Windows 命令行 -->
      <div style="border: 1px solid #e2e8f0; border-radius: 6px; padding: 12px; margin-bottom: 15px; background: #ffffff;">
        <div style="font-weight: bold; margin-bottom: 6px; color: #2d3748; font-size: 0.95em;">
          💻 Windows 本地映射命令行 (映射为 Z: 盘)：
        </div>
        <div style="font-family: monospace; font-size: 0.85em; background: #1a202c; color: #68d391; padding: 8px 10px; border-radius: 4px; overflow-x: auto; margin-bottom: 8px; word-break: break-all;">
          {{ cmdText }}
        </div>
        <button
          @click="copyText(cmdText, 'Windows 映射命令行已复制！打开 cmd 执行即可。')"
          class="button button--flat"
          style="background: #4a5568; color: #fff; border-radius: 4px; padding: 4px 10px; font-size: 0.8em;"
        >
          复制映射命令
        </button>
      </div>

      <!-- 多端使用指引 -->
      <div style="font-size: 0.9em; color: #4a5568; line-height: 1.6;">
        <div style="font-weight: bold; color: #2b6cb0; margin-bottom: 4px;">📖 多端设备连接说明：</div>
        <ul style="padding-left: 1.2em; margin: 0;">
          <li><strong>Windows 资源管理器：</strong> 打开“此电脑” -> 点击菜单栏“映射网络驱动器” -> 粘贴上方 WebDAV 地址。</li>
          <li><strong>Mac 苹果电脑 Finder：</strong> 打开 Finder -> 快捷键 <code>Cmd + K</code> -> 输入上方 WebDAV 地址即可挂载。</li>
          <li><strong>手机/平板播放器 (Infuse / nPlayer / ES文件浏览器)：</strong> 添加 WebDAV 源，路径填 <code>/dav/</code>，账号密码与网盘登录一致。</li>
        </ul>
        <div style="margin-top: 8px; font-size: 0.85em; color: #a0aec0;">
          * 映射登录账号与密码即为您的网盘登录账号密码 (默认: admin / admin)。
        </div>
      </div>
    </div>

    <div class="card-action" style="margin-top: 1em; border-top: 1px solid rgba(0,0,0,0.08); padding-top: 0.8em; text-align: right;">
      <button
        type="button"
        @click="$store.commit('closeHovers')"
        class="button button--flat"
        style="background: #e2e8f0; color: #4a5568; border-radius: 4px;"
      >
        关闭看板
      </button>
    </div>
  </div>
</template>

<script>
export default {
  name: "webDavHelp",
  computed: {
    webdavUrl() {
      const origin = window.location.origin;
      return `${origin.replace(/\/$/, "")}/dav/`;
    },
    cmdText() {
      const origin = window.location.origin.replace(/\/$/, "");
      return `net use Z: "${origin}/dav" /user:admin admin`;
    },
  },
  methods: {
    copyText(text, successMsg) {
      if (navigator.clipboard && navigator.clipboard.writeText) {
        navigator.clipboard.writeText(text).then(() => {
          this.$showSuccess(successMsg);
        }).catch(() => {
          this.fallbackCopy(text, successMsg);
        });
      } else {
        this.fallbackCopy(text, successMsg);
      }
    },
    fallbackCopy(text, successMsg) {
      const textArea = document.createElement("textarea");
      textArea.value = text;
      document.body.appendChild(textArea);
      textArea.select();
      try {
        document.execCommand("copy");
        this.$showSuccess(successMsg);
      } catch (err) {
        this.$showError("复制失败，请手动选中复制");
      }
      document.body.removeChild(textArea);
    },
  },
};
</script>
