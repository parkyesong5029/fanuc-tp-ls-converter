'use strict';

const { MAGIC, isCompressedTP, decompressTP, compressTP } = require('./lzss');
const { parseTP, tpToLs, decodeInstruction, decodePositions } = require('./tp-to-ls');
const { parseLsText, encodeInstruction, encodePositions, lsToRawTp, lsToTp } = require('./ls-to-tp');
const { loadCommentsFromDir } = require('./comments');

module.exports = {
  MAGIC,
  isCompressedTP,
  decompressTP,
  compressTP,
  parseTP,
  tpToLs,
  decodeInstruction,
  decodePositions,
  parseLsText,
  encodeInstruction,
  encodePositions,
  lsToRawTp,
  lsToTp,
  loadCommentsFromDir,
};
