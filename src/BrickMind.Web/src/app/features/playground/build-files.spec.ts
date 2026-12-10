import { buildImageUrl, modelDownloadUrl, previewImageUrl } from './build-files';

describe('build-files', () => {
  it('compone gli indirizzi di immagini e modello', () => {
    expect(buildImageUrl('p1', 2)).toBe('/api/playground/projects/p1/build/image?v=2');
    expect(buildImageUrl('p1', 2, 3)).toBe('/api/playground/projects/p1/build/image?v=2&step=3');
    expect(modelDownloadUrl('p1')).toBe('/api/playground/projects/p1/build/model.ldr');
    expect(buildImageUrl('a/b', 1)).toBe('/api/playground/projects/a%2Fb/build/image?v=1');
    expect(previewImageUrl('p1', 2)).toBe('/api/playground/projects/p1/preview/image?v=2');
    expect(previewImageUrl('p1', 2, true)).toBe('/api/playground/projects/p1/preview/image?v=2&owned=1');
  });
});
