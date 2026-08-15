package http

import "testing"

func TestSanitizeClientIP(t *testing.T) {
	tests := []struct {
		in, want string
	}{
		{"169.254.138.203%本地连接", "169.254.138.203"},
		{"169.254.138.203%12", "169.254.138.203"},
		{"192.168.1.8:52344", "192.168.1.8"},
		{"192.168.1.8", "192.168.1.8"},
		{"[fe80::1%本地连接]:8080", "fe80::1"},
		{"fe80::1%eth0", "fe80::1"},
		{"", ""},
	}
	for _, tc := range tests {
		if got := sanitizeClientIP(tc.in); got != tc.want {
			t.Fatalf("sanitizeClientIP(%q)=%q, want %q", tc.in, got, tc.want)
		}
	}
}
