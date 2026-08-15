package http

import (
	"context"
	"html"
	"net/http"
	"os"
	"strings"

	"golang.org/x/net/webdav"

	"github.com/filebrowser/filebrowser/v2/settings"
	"github.com/filebrowser/filebrowser/v2/storage"
	"github.com/filebrowser/filebrowser/v2/users"
)

const webdavPrefix = "/dav"

func newWebDAVHandler(store *storage.Storage, server *settings.Server) http.Handler {
	locks := webdav.NewMemLS()

	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		w.Header().Set("DAV", "1, 2")
		w.Header().Set("MS-Author-Via", "DAV")
		w.Header().Add("Allow", "OPTIONS, PROPFIND, GET, HEAD, PUT, DELETE, MKCOL, COPY, MOVE, LOCK, UNLOCK")

		// 浏览器打开 /dav/ 发的是 GET，目录本身不是网页。给说明页，避免 Method Not Allowed。
		if r.Method == http.MethodGet || r.Method == http.MethodHead {
			if trimmed := strings.TrimSuffix(r.URL.Path, "/"); trimmed == webdavPrefix {
				writeWebDAVHelp(w, r)
				return
			}
		}

		username, password, ok := r.BasicAuth()
		if !ok || username == "" {
			w.Header().Set("WWW-Authenticate", `Basic realm="File Browser WebDAV"`)
			http.Error(w, "401 Unauthorized", http.StatusUnauthorized)
			return
		}

		user, err := store.Users.Get(server.Root, username)
		if err != nil || !users.CheckPwd(password, user.Password) {
			w.Header().Set("WWW-Authenticate", `Basic realm="File Browser WebDAV"`)
			http.Error(w, "401 Unauthorized", http.StatusUnauthorized)
			return
		}

		root := user.FullPath("/")
		var fs webdav.FileSystem = webdav.Dir(root)
		if !canWriteWebDAV(user) {
			fs = readOnlyWebDAV{FileSystem: fs}
		}

		h := &webdav.Handler{
			Prefix:     webdavPrefix,
			FileSystem: fs,
			LockSystem: locks,
		}
		h.ServeHTTP(w, r)
	})
}

func writeWebDAVHelp(w http.ResponseWriter, r *http.Request) {
	scheme := "http"
	if r.TLS != nil {
		scheme = "https"
	}
	host := r.Host
	if host == "" {
		host = "127.0.0.1:8080"
	}
	davURL := scheme + "://" + host + "/dav/"
	webURL := scheme + "://" + host + "/"
	page := `<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>WebDAV 挂载说明</title>
<style>
body{font-family:"Microsoft YaHei","Segoe UI",sans-serif;max-width:720px;margin:40px auto;padding:0 20px;color:#222;line-height:1.6}
code,input{font-family:Consolas,monospace}
.box{background:#f6f7f9;border:1px solid #e2e5ea;border-radius:8px;padding:12px 14px;word-break:break-all}
.warn{color:#8a5a00;background:#fff8e6;border-color:#f0d78c}
h1{font-size:22px;margin-bottom:8px}
li{margin:6px 0}
</style>
</head>
<body>
<h1>这是 WebDAV 挂载地址，不是网页</h1>
<p class="box warn">请不要用浏览器打开这个地址来浏览文件。浏览器只会发送 GET，无法列出网盘目录。</p>
<p>正确连接地址：</p>
<p class="box">` + html.EscapeString(davURL) + `</p>
<p>请用下面的方式挂载（账号密码与网盘登录相同，默认 admin / admin）：</p>
<ul>
<li><b>网页管理文件：</b>打开 <a href="` + html.EscapeString(webURL) + `">` + html.EscapeString(webURL) + `</a></li>
<li><b>Windows：</b>此电脑 → 映射网络驱动器，文件夹填上面的 WebDAV 地址；或执行<br>
<code>net use Z: "` + html.EscapeString(strings.TrimSuffix(davURL, "/")) + `" /user:admin admin</code></li>
<li><b>手机 App（Infuse / nPlayer / ES）：</b>新增 WebDAV，服务器填 IP 和端口，路径填 <code>/dav/</code></li>
</ul>
</body>
</html>`
	w.Header().Set("Content-Type", "text/html; charset=utf-8")
	w.WriteHeader(http.StatusOK)
	if r.Method != http.MethodHead {
		_, _ = w.Write([]byte(page))
	}
}

func canWriteWebDAV(user *users.User) bool {
	return user.Perm.Create || user.Perm.Modify || user.Perm.Delete || user.Perm.Rename
}

type readOnlyWebDAV struct {
	webdav.FileSystem
}

func (fs readOnlyWebDAV) Mkdir(ctx context.Context, name string, perm os.FileMode) error {
	return os.ErrPermission
}

func (fs readOnlyWebDAV) RemoveAll(ctx context.Context, name string) error {
	return os.ErrPermission
}

func (fs readOnlyWebDAV) Rename(ctx context.Context, oldName, newName string) error {
	return os.ErrPermission
}

func (fs readOnlyWebDAV) OpenFile(ctx context.Context, name string, flag int, perm os.FileMode) (webdav.File, error) {
	if flag&(os.O_WRONLY|os.O_RDWR|os.O_APPEND|os.O_CREATE|os.O_TRUNC) != 0 {
		return nil, os.ErrPermission
	}
	return fs.FileSystem.OpenFile(ctx, name, flag, perm)
}
