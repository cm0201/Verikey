// 跨语言互操作向量生成器。
//
// 直接复用 Flutter 原项目的加密实现，产出权威真值，供 C# 端（Verikey.Core）
// 逐字节比对，确认移植后的实现与原版完全互通。
//
// 运行方式（在仓库根目录）：
//   dart run --packages=<原项目>/.dart_tool/package_config.json tools/gen_vectors.dart > vectors.json
//
// 注意：原项目的 argon2.dart 依赖 flutter/foundation.dart 的 compute()，
// 无法在纯 Dart 下运行，因此这里用同样的 cryptography 包参数直接调用
// Argon2id，参数与原项目 Argon2Params.default 完全一致。

import 'dart:convert';
import 'dart:typed_data';

import 'package:cryptography/cryptography.dart';
import 'package:verikey/core/crypto/base32.dart';
import 'package:verikey/core/crypto/hkdf_sm3.dart';
import 'package:verikey/core/crypto/sm3.dart';
import 'package:verikey/core/crypto/sm4_ctr_hmac_sm3.dart';
import 'package:verikey/core/otpauth/otpauth_uri.dart';
import 'package:verikey/core/totp/totp_generator.dart';
import 'package:verikey/data/crypto/sm_aead.dart';

String hex(List<int> bytes) =>
    bytes.map((b) => b.toRadixString(16).padLeft(2, '0')).join();

Uint8List fromHex(String text) {
  final out = Uint8List(text.length ~/ 2);
  for (var i = 0; i < out.length; i++) {
    out[i] = int.parse(text.substring(i * 2, i * 2 + 2), radix: 16);
  }
  return out;
}

Future<void> main() async {
  final vectors = <String, dynamic>{};

  // ---- Argon2id：与原项目 Argon2Params.default（64MB / t=3 / p=2 / 32B）一致 ----
  final argon = Argon2id(
    memory: 65536,
    parallelism: 2,
    iterations: 3,
    hashLength: 32,
  );
  final salt = fromHex('000102030405060708090a0b0c0d0e0f');
  final kek = await argon.deriveKey(
    secretKey: SecretKey(utf8.encode('correct horse battery staple')),
    nonce: salt,
  );
  vectors['argon2id'] = {
    'password': 'correct horse battery staple',
    'salt': hex(salt),
    'memoryKb': 65536,
    'iterations': 3,
    'parallelism': 2,
    'hashLength': 32,
    'derived': hex(await kek.extractBytes()),
  };

  // ---- SM3 摘要 ----
  vectors['sm3'] = {
    'input': hex(utf8.encode('abc')),
    'digest': hex(sm3Bytes(utf8.encode('abc'))),
  };

  // ---- HMAC-SM3 ----
  vectors['sm3Hmac'] = {
    'key': hex(fromHex('00112233445566778899aabbccddeeff')),
    'data': hex(utf8.encode('verikey interop check')),
    'mac': hex(sm3Hmac(
        fromHex('00112233445566778899aabbccddeeff'),
        utf8.encode('verikey interop check'))),
  };

  // ---- HKDF-SM3 ----
  vectors['hkdfSm3'] = {
    'ikm': hex(fromHex('0f0e0d0c0b0a09080706050403020100')),
    'salt': hex(Uint8List(32)),
    'info': hex(utf8.encode('encver')),
    'length': 16,
    'output': hex(hkdfSm3(
      ikm: fromHex('0f0e0d0c0b0a09080706050403020100'),
      salt: Uint8List(32),
      info: utf8.encode('encver'),
      length: 16,
    )),
  };

  // ---- SM4-CTR + HMAC-SM3 原语 ----
  final sm4Key = fromHex('0123456789abcdeffedcba9876543210');
  final macKey = fromHex('00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff');
  final nonce = fromHex('aabbccddeeff001122334455');
  final plaintext = utf8.encode('Verikey 国密互通测试 payload');
  final aad = utf8.encode('entry-aad');
  final blob = await sm4CtrHmacSm3Encrypt(
    key: sm4Key,
    macKey: macKey,
    plaintext: plaintext,
    aad: aad,
    nonce: nonce,
  );
  vectors['sm4CtrHmacSm3'] = {
    'key': hex(sm4Key),
    'macKey': hex(macKey),
    'nonce': hex(nonce),
    'aad': hex(aad),
    'plaintext': hex(plaintext),
    'ciphertext': hex(blob.ciphertext),
    'mac': hex(blob.mac),
  };

  // ---- 业务 AEAD：三种 AAD 命名空间编码 ----
  final masterKey = fromHex('aabbccddeeff00112233445566778899aabbccddeeff00112233445566778899');

  final wrapBlob = await smAeadEncrypt(
    masterKey: masterKey,
    plaintext: fromHex('00112233445566778899aabbccddeeff'),
    aadNamespace: Uint8List.fromList('wrap-v3'.codeUnits),
  );
  vectors['aeadWrapV3'] = {
    'masterKey': hex(masterKey),
    'nonce': hex(wrapBlob.nonce),
    'ciphertext': hex(wrapBlob.ciphertext),
    'mac': hex(wrapBlob.mac),
  };

  final backupBlob = await smAeadEncrypt(
    masterKey: masterKey,
    plaintext: utf8.encode('{"entries":[]}'),
    aadNamespace: utf8.encode('backup-v3'),
  );
  vectors['aeadBackupV3'] = {
    'masterKey': hex(masterKey),
    'nonce': hex(backupBlob.nonce),
    'ciphertext': hex(backupBlob.ciphertext),
    'mac': hex(backupBlob.mac),
  };

  final entryId = '9f1a2b3c-4d5e-6f70-8192-a3b4c5d6e7f8';
  final entryBlob = await smAeadEncrypt(
    masterKey: masterKey,
    plaintext: fromHex('0102030405060708090a0b0c0d0e0f10'),
    aadNamespace: Uint8List.fromList(entryId.codeUnits),
  );
  vectors['aeadEntry'] = {
    'masterKey': hex(masterKey),
    'entryId': entryId,
    'nonce': hex(entryBlob.nonce),
    'ciphertext': hex(entryBlob.ciphertext),
    'mac': hex(entryBlob.mac),
  };

  // ---- Base32 ----
  final b32Input = fromHex('0102030405060708090a0b0c0d0e0f10');
  vectors['base32'] = {
    'input': hex(b32Input),
    'encoded': base32Encode(b32Input),
    'decoded': hex(base32Decode(base32Encode(b32Input))),
  };

  // ---- TOTP（RFC 6238 附录 B 测试向量）----
  final totpSecret = base32Decode('GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ');
  final totpTimes = [59, 1111111109, 1111111111, 1234567890, 2000000000, 20000000000];
  vectors['totp'] = {
    'secretBase32': 'GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ',
    'digits': 8,
    'algorithm': 'SHA1',
    'codes': [
      for (final t in totpTimes)
        {
          'unixSeconds': t,
          'code': TotpGenerator(
            secret: totpSecret,
            algorithm: TotpAlgorithm.sha1,
            digits: 8,
          ).generateAtUnixSeconds(t),
        },
    ],
  };

  // ---- otpauth URI 解析 ----
  const sampleUri =
      'otpauth://totp/Example%20Inc:alice@example.com?secret=JBSWY3DPEHPK3PXP&issuer=Example%20Inc&algorithm=SHA256&digits=8&period=60';
  final parsed = parseOtpAuthUri(sampleUri);
  vectors['otpauth'] = {
    'uri': sampleUri,
    'type': parsed.type.name,
    'issuer': parsed.issuer,
    'accountName': parsed.accountName,
    'secretBase32': base32Encode(parsed.secret),
    'algorithm': parsed.algorithm.label,
    'digits': parsed.digits,
    'period': parsed.period,
    'counter': parsed.counter,
    'roundTripUri': parsed.toUri(),
  };

  print(const JsonEncoder.withIndent('  ').convert(vectors));
}
