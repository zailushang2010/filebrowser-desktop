package http

import (
	"io"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/asdine/storm/v3"

	"github.com/filebrowser/filebrowser/v2/settings"
	"github.com/filebrowser/filebrowser/v2/storage/bolt"
	"github.com/filebrowser/filebrowser/v2/users"
)

func setupWebDAV(t *testing.T) (http.Handler, string) {
	t.Helper()

	root := t.TempDir()
	if err := os.WriteFile(filepath.Join(root, "hello.txt"), []byte("hello-webdav"), 0o644); err != nil {
		t.Fatalf("write fixture: %v", err)
	}

	db, err := storm.Open(filepath.Join(t.TempDir(), "db"))
	if err != nil {
		t.Fatalf("open db: %v", err)
	}
	t.Cleanup(func() { _ = db.Close() })

	store, err := bolt.NewStorage(db)
	if err != nil {
		t.Fatalf("storage: %v", err)
	}

	hash, err := users.HashPwd("admin")
	if err != nil {
		t.Fatalf("hash: %v", err)
	}
	if err := store.Users.Save(&users.User{
		Username: "admin",
		Password: hash,
		Scope:    ".",
		Perm: users.Permissions{
			Admin: true, Download: true, Modify: true, Create: true,
			Delete: true, Rename: true, Share: true, Execute: true,
		},
	}); err != nil {
		t.Fatalf("save user: %v", err)
	}
	if err := store.Settings.Save(&settings.Settings{Key: []byte("test-key")}); err != nil {
		t.Fatalf("save settings: %v", err)
	}

	return newWebDAVHandler(store, &settings.Server{Root: root}), root
}

func TestWebDAVPropfindWithoutAuthReturns401(t *testing.T) {
	handler, _ := setupWebDAV(t)
	req := httptest.NewRequest("PROPFIND", "/dav/", nil)
	req.Header.Set("Depth", "1")
	rec := httptest.NewRecorder()
	handler.ServeHTTP(rec, req)
	if rec.Code != http.StatusUnauthorized {
		t.Fatalf("expected 401, got %d body=%s", rec.Code, rec.Body.String())
	}
	if rec.Header().Get("WWW-Authenticate") == "" {
		t.Fatal("expected WWW-Authenticate challenge")
	}
}

func TestWebDAVRejectsWrongPassword(t *testing.T) {
	handler, _ := setupWebDAV(t)
	req := httptest.NewRequest("PROPFIND", "/dav/", nil)
	req.SetBasicAuth("admin", "wrong")
	req.Header.Set("Depth", "1")
	rec := httptest.NewRecorder()
	handler.ServeHTTP(rec, req)
	if rec.Code != http.StatusUnauthorized {
		t.Fatalf("expected 401, got %d", rec.Code)
	}
}

func TestWebDAVPropfindWithAuthListsFiles(t *testing.T) {
	handler, _ := setupWebDAV(t)
	req := httptest.NewRequest("PROPFIND", "/dav/", nil)
	req.SetBasicAuth("admin", "admin")
	req.Header.Set("Depth", "1")
	rec := httptest.NewRecorder()
	handler.ServeHTTP(rec, req)
	if rec.Code != http.StatusMultiStatus {
		t.Fatalf("expected 207, got %d body=%s", rec.Code, rec.Body.String())
	}
	if !strings.Contains(rec.Body.String(), "hello.txt") {
		t.Fatalf("expected listing to include hello.txt, body=%s", rec.Body.String())
	}
}

func TestWebDAVBrowserGetRootShowsHelp(t *testing.T) {
	handler, _ := setupWebDAV(t)
	req := httptest.NewRequest(http.MethodGet, "/dav/", nil)
	rec := httptest.NewRecorder()
	handler.ServeHTTP(rec, req)
	if rec.Code != http.StatusOK {
		t.Fatalf("expected 200 help page, got %d body=%s", rec.Code, rec.Body.String())
	}
	body := rec.Body.String()
	if !strings.Contains(body, "WebDAV") || !strings.Contains(body, "/dav/") {
		t.Fatalf("expected browser help page, body=%s", body)
	}
	if rec.Header().Get("Content-Type") == "" || !strings.Contains(rec.Header().Get("Content-Type"), "text/html") {
		t.Fatalf("expected text/html, got %q", rec.Header().Get("Content-Type"))
	}
}

func TestWebDAVGetFileWithAuth(t *testing.T) {
	handler, _ := setupWebDAV(t)
	req := httptest.NewRequest(http.MethodGet, "/dav/hello.txt", nil)
	req.SetBasicAuth("admin", "admin")
	rec := httptest.NewRecorder()
	handler.ServeHTTP(rec, req)
	if rec.Code != http.StatusOK {
		t.Fatalf("expected 200, got %d body=%s", rec.Code, rec.Body.String())
	}
	body, _ := io.ReadAll(rec.Body)
	if string(body) != "hello-webdav" {
		t.Fatalf("unexpected body %q", body)
	}
}
