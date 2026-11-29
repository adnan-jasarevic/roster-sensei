import axios from 'axios';

// Turns an API error into a readable message. Handles the { message } responses from the
// controllers, the ValidationProblemDetails returned by the validation filter, and the
// ProblemDetails of a 429 (rate limit or login lockout), which says how long to wait.
export function getApiErrorMessage(err: unknown, fallback: string): string {
    if (!axios.isAxiosError(err) || !err.response?.data) return fallback;

    const data = err.response.data as { message?: string; detail?: string; errors?: Record<string, string[]> };

    if (err.response.status === 429 && data.detail) return data.detail;

    if (data.errors) {
        const messages = Object.values(data.errors).flat();
        if (messages.length > 0) return messages.join(' ');
    }

    return data.message || fallback;
}
