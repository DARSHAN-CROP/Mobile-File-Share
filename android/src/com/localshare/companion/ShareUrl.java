package com.localshare.companion;

import java.net.URI;

/** Strict validation for URLs produced by the Windows sharing app. */
final class ShareUrl {
    final String origin, path;
    private ShareUrl(String origin, String path) { this.origin = origin; this.path = path; }
    static ShareUrl parse(String value) {
        try {
            URI u = new URI(value);
            if (!"http".equalsIgnoreCase(u.getScheme()) || u.getUserInfo() != null || u.getFragment() != null ||
                u.getPort() < 1024 || u.getPort() > 65535 || u.getHost() == null ||
                !u.getRawPath().matches("/[0-9a-f]{64}/")) return null;
            String[] parts = u.getHost().split("\\.", -1);
            if (parts.length != 4) return null;
            int[] b = new int[4];
            for (int i=0;i<4;i++) {
                if (!parts[i].matches("0|[1-9][0-9]{0,2}")) return null;
                b[i] = Integer.parseInt(parts[i]); if (b[i] > 255) return null;
            }
            if (!(b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168))) return null;
            String origin = "http://" + u.getHost() + ":" + u.getPort();
            if (!u.getRawAuthority().equals(u.getHost() + ":" + u.getPort())) return null;
            return new ShareUrl(origin, u.getRawPath());
        } catch (Exception ex) { return null; }
    }
    boolean allows(String value) {
        ShareUrl candidate = parse(value);
        return candidate != null && origin.equals(candidate.origin) && path.equals(candidate.path);
    }
}
