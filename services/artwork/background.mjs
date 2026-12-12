export const imageId = value => typeof value === 'string' && /^[a-zA-Z0-9_]{1,64}$/.test(value);

// Keep the largest usable 16:9 crop, even beyond the gallery limit. Artwork
// comes first, so equal scores retain the artwork and the original IGDB order.
export function bestBackground(game) {
    let best = null, score = 0;
    for (const group of [game.artworks, game.screenshots]) {
        for (const { image_id, width, height } of group || []) {
            if (!imageId(image_id) || !Number.isSafeInteger(width) || !Number.isSafeInteger(height) ||
                width <= height || height <= 0) continue;
            // The desktop client downloads at most the 4K fit. A tall poster-sized
            // artwork must not outrank a sharper 16:9 frame after that resize.
            const scale = Math.min(1, 3840 / width, 2160 / height);
            const usable = Math.min(width * 9, height * 16) * scale;
            if (usable > score) {
                score = usable;
                best = { imageId: image_id, width, height };
            }
        }
    }
    return best;
}
