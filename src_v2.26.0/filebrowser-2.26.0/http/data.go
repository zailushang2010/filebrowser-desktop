package http

import (
	"log"
	"net"
	"net/http"
	"strconv"
	"strings"

	"github.com/tomasen/realip"

	"github.com/filebrowser/filebrowser/v2/rules"
	"github.com/filebrowser/filebrowser/v2/runner"
	"github.com/filebrowser/filebrowser/v2/settings"
	"github.com/filebrowser/filebrowser/v2/storage"
	"github.com/filebrowser/filebrowser/v2/users"
)

type handleFunc func(w http.ResponseWriter, r *http.Request, d *data) (int, error)

type data struct {
	*runner.Runner
	settings *settings.Settings
	server   *settings.Server
	store    *storage.Storage
	user     *users.User
	raw      interface{}
}

// Check implements rules.Checker.
func (d *data) Check(path string) bool {
	if d.user.HideDotfiles && rules.MatchHidden(path) {
		return false
	}

	allow := true
	for _, rule := range d.settings.Rules {
		if rule.Matches(path) {
			allow = rule.Allow
		}
	}

	for _, rule := range d.user.Rules {
		if rule.Matches(path) {
			allow = rule.Allow
		}
	}

	return allow
}

func handle(fn handleFunc, prefix string, store *storage.Storage, server *settings.Server) http.Handler {
	handler := http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		for k, v := range globalHeaders {
			w.Header().Set(k, v)
		}

		settings, err := store.Settings.Get()
		if err != nil {
			log.Fatalf("ERROR: couldn't get settings: %v\n", err)
			return
		}

		status, err := fn(w, r, &data{
			Runner:   &runner.Runner{Enabled: server.EnableExec, Settings: settings},
			store:    store,
			settings: settings,
			server:   server,
		})

		if (status >= 400 || err != nil) && !isQuietUnauthorized(r.URL.Path, status, err) {
			clientIP := sanitizeClientIP(realip.FromRequest(r))
			if clientIP == "" {
				clientIP = sanitizeClientIP(r.RemoteAddr)
			}
			if err != nil {
				log.Printf("%s: %d %s %v", r.URL.Path, status, clientIP, err)
			} else {
				log.Printf("%s: %d %s", r.URL.Path, status, clientIP)
			}
		}

		if status != 0 {
			txt := http.StatusText(status)
			http.Error(w, strconv.Itoa(status)+" "+txt, status)
			return
		}
	})

	return stripPrefix(prefix, handler)
}

func isQuietUnauthorized(path string, status int, err error) bool {
	return err == nil && status == http.StatusUnauthorized && strings.HasSuffix(path, "/renew")
}

// sanitizeClientIP strips :port and Windows/IPv6 zone IDs
// (e.g. "169.254.138.203%本地连接") so logs stay readable.
func sanitizeClientIP(ip string) string {
	ip = strings.TrimSpace(ip)
	if ip == "" {
		return ""
	}
	if host, _, err := net.SplitHostPort(ip); err == nil {
		ip = host
	}
	ip = strings.Trim(ip, "[]")
	if i := strings.Index(ip, "%"); i >= 0 {
		ip = ip[:i]
	}
	return ip
}
