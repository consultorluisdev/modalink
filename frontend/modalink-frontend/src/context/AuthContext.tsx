import { createContext, useCallback, useEffect, useState } from "react";
import type { ReactNode } from "react";

const TOKEN_KEY = "token";
const USER_KEY = "user";

export interface User{
    id: number;
    name: string;
    email: string;
    role: string;
    isActive: boolean;
}

interface AuthContextType {
    token: string | null,
    user: User | null;
    isAuthenticated: boolean;
    login: (token: string, user: User) => void;
    logout: () => void;
}

// eslint-disable-next-line react-refresh/only-export-components
export const AuthContext = createContext<AuthContextType | null>(null);

function isTokenExpired(token: string | null): boolean {
    if (!token) return true;
    try {
        const payload = token.split(".")[1];
        if (!payload) return true;
        const normalized = payload.replace(/-/g, "+").replace(/_/g, "/");
        const padded = normalized.padEnd(Math.ceil(normalized.length / 4) * 4, "=");
        const decoded = JSON.parse(atob(padded)) as { exp?: number };
        if (typeof decoded.exp !== "number") return false;
        return decoded.exp * 1000 <= Date.now();
    } catch {
        return true;
    }
}

export function AuthProvider({ children }: { children: ReactNode }){
    const [token, setToken] = useState<string | null>(() => {
        const stored = localStorage.getItem(TOKEN_KEY);
        if (!stored || isTokenExpired(stored)) {
            localStorage.removeItem(TOKEN_KEY);
            localStorage.removeItem(USER_KEY);
            return null;
        }
        return stored;
    });
    const [user, setUser] = useState<User | null>(() => {
        const storedToken = localStorage.getItem(TOKEN_KEY);
        if (!storedToken || isTokenExpired(storedToken)) return null;
        try {
            const u = localStorage.getItem(USER_KEY);
            return u ? JSON.parse(u) : null;
        } catch {
            return null;
        }
    });

    const logout = useCallback(() => {
        setToken(null);
        setUser(null);
        localStorage.removeItem(TOKEN_KEY);
        localStorage.removeItem(USER_KEY);
    }, []);

    useEffect(() => {
        if (!token) return;
        if (isTokenExpired(token)) {
            logout();
            return;
        }
        const interval = window.setInterval(() => {
            if (isTokenExpired(token)) logout();
        }, 30000);
        return () => window.clearInterval(interval);
    }, [token, logout]);

    const isAuthenticated = Boolean(token) && !isTokenExpired(token);

    function login(token: string, user: User) {
        setToken(token);
        setUser(user);
        localStorage.setItem(TOKEN_KEY, token);
        localStorage.setItem(USER_KEY, JSON.stringify(user));
    }
    return(
        <AuthContext.Provider value={{ token, user, isAuthenticated, login, logout }}>
            {children}
        </AuthContext.Provider>
    );
}
