/** Where the API lives: "/api" in production (the Pages proxy), the dev server's address otherwise. */
export const API_BASE_URL: string = import.meta.env.VITE_API_BASE_URL ?? 'https://localhost:7185/api';
