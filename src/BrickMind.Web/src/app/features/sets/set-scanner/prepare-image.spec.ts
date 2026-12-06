import { MAX_IMAGE_SIDE, captureFrame, prepareImage } from './prepare-image';

describe('prepareImage', () => {
  const original = new Blob([new Uint8Array([1, 2, 3])], { type: 'image/png' });
  const jpeg = new Blob([new Uint8Array([9])], { type: 'image/jpeg' });
  let drawImage: ReturnType<typeof vi.fn>;
  let canvases: HTMLCanvasElement[];

  beforeEach(() => {
    drawImage = vi.fn();
    canvases = [];
    vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockImplementation(function (
      this: HTMLCanvasElement,
    ) {
      canvases.push(this);
      return { drawImage } as unknown as CanvasRenderingContext2D;
    } as unknown as HTMLCanvasElement['getContext']);
    vi.spyOn(HTMLCanvasElement.prototype, 'toBlob').mockImplementation(
      (callback, type, quality) => {
        expect(type).toBe('image/jpeg');
        expect(quality).toBeGreaterThan(0.5);
        callback(jpeg);
      },
    );
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  const stubBitmap = (width: number, height: number) => {
    const bitmap = { width, height, close: vi.fn() };
    const create = vi.fn().mockResolvedValue(bitmap);
    vi.stubGlobal('createImageBitmap', create);
    return { bitmap, create };
  };

  it('senza createImageBitmap invia il file originale', async () => {
    vi.stubGlobal('createImageBitmap', undefined);

    expect(await prepareImage(original)).toBe(original);
  });

  it('riduce le foto grandi mantenendo le proporzioni e converte in JPEG', async () => {
    const { bitmap, create } = stubBitmap(4000, 3000);

    const result = await prepareImage(original);

    expect(result).toBe(jpeg);
    expect(create).toHaveBeenCalledWith(original, { imageOrientation: 'from-image' });
    expect(canvases[0].width).toBe(MAX_IMAGE_SIDE);
    expect(canvases[0].height).toBe(960);
    expect(drawImage).toHaveBeenCalledWith(bitmap, 0, 0, MAX_IMAGE_SIDE, 960);
    expect(bitmap.close).toHaveBeenCalled();
  });

  it('riduce anche le foto verticali sul lato lungo', async () => {
    stubBitmap(1500, 3000);

    await prepareImage(original);

    expect(canvases[0].width).toBe(640);
    expect(canvases[0].height).toBe(MAX_IMAGE_SIDE);
  });

  it('non ingrandisce le foto piccole', async () => {
    stubBitmap(800, 600);

    await prepareImage(original);

    expect(canvases[0].width).toBe(800);
    expect(canvases[0].height).toBe(600);
  });

  it('se la decodifica fallisce invia il file originale', async () => {
    vi.stubGlobal(
      'createImageBitmap',
      vi.fn().mockRejectedValue(new Error('formato non supportato')),
    );

    expect(await prepareImage(original)).toBe(original);
  });

  it('se la conversione non produce un file invia il file originale', async () => {
    stubBitmap(2000, 1000);
    vi.mocked(HTMLCanvasElement.prototype.toBlob).mockImplementation((callback) => callback(null));

    expect(await prepareImage(original)).toBe(original);
  });
});

describe('captureFrame', () => {
  afterEach(() => vi.restoreAllMocks());

  it('cattura il fotogramma corrente ridimensionato', async () => {
    const drawImage = vi.fn();
    const jpeg = new Blob([new Uint8Array([9])], { type: 'image/jpeg' });
    vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue({
      drawImage,
    } as unknown as CanvasRenderingContext2D);
    vi.spyOn(HTMLCanvasElement.prototype, 'toBlob').mockImplementation((callback) =>
      callback(jpeg),
    );
    const video = document.createElement('video');
    Object.defineProperty(video, 'videoWidth', { value: 1920 });
    Object.defineProperty(video, 'videoHeight', { value: 1080 });

    const frame = await captureFrame(video);

    expect(frame).toBe(jpeg);
    expect(drawImage).toHaveBeenCalledWith(video, 0, 0, MAX_IMAGE_SIDE, 720);
  });
});
