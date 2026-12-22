// SPDX-License-Identifier: MIT
pragma solidity ^0.8.24;

import {Test} from "forge-std/Test.sol";
import {BatchRegistry} from "../src/BatchRegistry.sol";

contract BatchRegistryTest is Test {
    BatchRegistry internal registry;

    uint256 internal constant SUPPLIER_PK = 0xA11CE;
    uint256 internal constant QC_PK = 0xB0B;
    uint256 internal constant BUYER_PK = 0xCAFE;
    uint256 internal constant RELAYER_PK = 0xDEAD;

    address internal supplier;
    address internal qc;
    address internal buyer;
    address internal relayer;

    bytes32 internal constant BATCH_ID = keccak256("BATCH-2026-0001");
    bytes32 internal constant MERKLE_ROOT = keccak256("merkle-root");
    bytes32 internal constant DOC_HASH = keccak256("doc-hash");

    uint256 internal deadline;

    event CheckpointRecorded(
        bytes32 indexed batchId,
        uint8 indexed status,
        bytes32 merkleRoot,
        bytes32 docHash,
        address indexed actor,
        uint256 nonce,
        uint256 timestamp
    );

    event SettlementEligible(bytes32 indexed batchId, address indexed buyer);

    function setUp() public {
        vm.warp(1_730_000_000);

        registry = new BatchRegistry();
        supplier = vm.addr(SUPPLIER_PK);
        qc = vm.addr(QC_PK);
        buyer = vm.addr(BUYER_PK);
        relayer = vm.addr(RELAYER_PK);

        registry.grantRole(registry.SUPPLIER_ROLE(), supplier);
        registry.grantRole(registry.QC_ROLE(), qc);
        registry.grantRole(registry.BUYER_ROLE(), buyer);

        deadline = block.timestamp + 1 days;
    }

    function _sign(
        uint256 privateKey,
        bytes32 batchId,
        bytes32 merkleRoot,
        bytes32 docHash,
        uint8 status,
        uint256 nonce,
        uint256 proofDeadline
    ) internal view returns (bytes memory) {
        bytes32 digest = registry.hashCheckpoint(
            batchId,
            merkleRoot,
            docHash,
            status,
            nonce,
            proofDeadline
        );
        (uint8 v, bytes32 r, bytes32 s) = vm.sign(privateKey, digest);
        return abi.encodePacked(r, s, v);
    }

    function _record(
        bytes memory signature,
        bytes32 batchId,
        bytes32 merkleRoot,
        bytes32 docHash,
        uint8 status,
        uint256 nonce,
        uint256 proofDeadline
    ) internal {
        vm.prank(relayer);
        registry.recordCheckpoint(
            batchId,
            merkleRoot,
            docHash,
            status,
            nonce,
            proofDeadline,
            signature
        );
    }

    function _recordNext(uint256 privateKey, BatchRegistry.BatchStatus status) internal {
        uint8 statusCode = uint8(status);
        uint256 nonce = registry.nonces(vm.addr(privateKey));
        bytes memory signature = _sign(
            privateKey,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            statusCode,
            nonce,
            deadline
        );
        _record(signature, BATCH_ID, MERKLE_ROOT, DOC_HASH, statusCode, nonce, deadline);
    }

    function test_ValidLifecycle() public {
        _recordNext(SUPPLIER_PK, BatchRegistry.BatchStatus.Created);

        BatchRegistry.BatchCheckpoint memory checkpoint = registry.checkpointOf(BATCH_ID);
        assertEq(uint256(uint8(checkpoint.status)), uint256(uint8(BatchRegistry.BatchStatus.Created)));
        assertEq(checkpoint.actor, supplier);
        assertEq(checkpoint.merkleRoot, MERKLE_ROOT);
        assertEq(checkpoint.docHash, DOC_HASH);
        assertEq(registry.nonces(supplier), 1);

        _recordNext(QC_PK, BatchRegistry.BatchStatus.QCPassed);
        checkpoint = registry.checkpointOf(BATCH_ID);
        assertEq(uint256(uint8(checkpoint.status)), uint256(uint8(BatchRegistry.BatchStatus.QCPassed)));
        assertEq(checkpoint.actor, qc);

        _recordNext(SUPPLIER_PK, BatchRegistry.BatchStatus.ExportCleared);
        checkpoint = registry.checkpointOf(BATCH_ID);
        assertEq(
            uint256(uint8(checkpoint.status)),
            uint256(uint8(BatchRegistry.BatchStatus.ExportCleared))
        );
        assertEq(checkpoint.actor, supplier);

        _recordNext(BUYER_PK, BatchRegistry.BatchStatus.Delivered);
        checkpoint = registry.checkpointOf(BATCH_ID);
        assertEq(uint256(uint8(checkpoint.status)), uint256(uint8(BatchRegistry.BatchStatus.Delivered)));
        assertEq(checkpoint.actor, buyer);

        assertEq(registry.nonces(supplier), 2);
        assertEq(registry.nonces(qc), 1);
        assertEq(registry.nonces(buyer), 1);
        assertTrue(registry.exists(BATCH_ID));
    }

    function test_EmitsCheckpointAndSettlement() public {
        _recordNext(SUPPLIER_PK, BatchRegistry.BatchStatus.Created);
        _recordNext(QC_PK, BatchRegistry.BatchStatus.QCPassed);
        _recordNext(SUPPLIER_PK, BatchRegistry.BatchStatus.ExportCleared);

        uint256 buyerNonce = registry.nonces(buyer);
        bytes memory signature = _sign(
            BUYER_PK,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.Delivered),
            buyerNonce,
            deadline
        );

        vm.expectEmit(true, true, true, true);
        emit CheckpointRecorded(
            BATCH_ID,
            uint8(BatchRegistry.BatchStatus.Delivered),
            MERKLE_ROOT,
            DOC_HASH,
            buyer,
            buyerNonce,
            block.timestamp
        );

        vm.expectEmit(true, true, false, false);
        emit SettlementEligible(BATCH_ID, buyer);

        _record(
            signature,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.Delivered),
            buyerNonce,
            deadline
        );
    }

    function test_RevertWhen_SkippingToDelivered() public {
        _recordNext(SUPPLIER_PK, BatchRegistry.BatchStatus.Created);

        uint256 nonce = registry.nonces(buyer);
        bytes memory signature = _sign(
            BUYER_PK,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.Delivered),
            nonce,
            deadline
        );

        vm.expectRevert(
            abi.encodeWithSelector(
                BatchRegistry.InvalidTransition.selector,
                BatchRegistry.BatchStatus.Created,
                BatchRegistry.BatchStatus.Delivered
            )
        );
        _record(
            signature,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.Delivered),
            nonce,
            deadline
        );
    }

    function test_RevertWhen_UnauthorizedSigner() public {
        _recordNext(SUPPLIER_PK, BatchRegistry.BatchStatus.Created);

        uint256 nonce = registry.nonces(relayer);
        bytes memory signature = _sign(
            RELAYER_PK,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.QCPassed),
            nonce,
            deadline
        );

        vm.expectRevert(
            abi.encodeWithSelector(
                BatchRegistry.UnauthorizedSigner.selector,
                relayer,
                registry.QC_ROLE()
            )
        );
        _record(
            signature,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.QCPassed),
            nonce,
            deadline
        );
    }

    function test_RevertWhen_SignatureExpired() public {
        _recordNext(SUPPLIER_PK, BatchRegistry.BatchStatus.Created);

        uint256 nonce = registry.nonces(qc);
        uint256 expiredDeadline = block.timestamp - 1;
        bytes memory signature = _sign(
            QC_PK,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.QCPassed),
            nonce,
            expiredDeadline
        );

        vm.expectRevert(
            abi.encodeWithSelector(
                BatchRegistry.SignatureExpired.selector,
                expiredDeadline
            )
        );
        _record(
            signature,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.QCPassed),
            nonce,
            expiredDeadline
        );
    }

    function test_RevertWhen_ReplayedSignature() public {
        _recordNext(SUPPLIER_PK, BatchRegistry.BatchStatus.Created);

        uint256 nonce = registry.nonces(qc);
        bytes memory signature = _sign(
            QC_PK,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.QCPassed),
            nonce,
            deadline
        );

        _record(
            signature,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.QCPassed),
            nonce,
            deadline
        );

        vm.expectRevert(
            abi.encodeWithSelector(
                BatchRegistry.InvalidNonce.selector,
                nonce,
                registry.nonces(qc)
            )
        );
        _record(
            signature,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.QCPassed),
            nonce,
            deadline
        );
    }

    function test_RevertWhen_NonceMismatch() public {
        _recordNext(SUPPLIER_PK, BatchRegistry.BatchStatus.Created);

        uint256 expectedNonce = registry.nonces(qc);
        uint256 nonce = expectedNonce + 1;
        bytes memory signature = _sign(
            QC_PK,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.QCPassed),
            nonce,
            deadline
        );

        vm.expectRevert(
            abi.encodeWithSelector(
                BatchRegistry.InvalidNonce.selector,
                nonce,
                expectedNonce
            )
        );
        _record(
            signature,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.QCPassed),
            nonce,
            deadline
        );
    }

    function test_RevertWhen_BatchDoesNotExist() public {
        uint256 nonce = registry.nonces(qc);
        bytes memory signature = _sign(
            QC_PK,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.QCPassed),
            nonce,
            deadline
        );

        vm.expectRevert(
            abi.encodeWithSelector(
                BatchRegistry.InvalidTransition.selector,
                BatchRegistry.BatchStatus.Created,
                BatchRegistry.BatchStatus.QCPassed
            )
        );
        _record(
            signature,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.QCPassed),
            nonce,
            deadline
        );
    }

    function test_RevertWhen_ZeroBatchId() public {
        uint256 nonce = registry.nonces(supplier);
        bytes memory signature = _sign(
            SUPPLIER_PK,
            bytes32(0),
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.Created),
            nonce,
            deadline
        );

        vm.expectRevert(BatchRegistry.InvalidBatchId.selector);
        _record(
            signature,
            bytes32(0),
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.Created),
            nonce,
            deadline
        );
    }

    function test_RevertWhen_ZeroMerkleRoot() public {
        uint256 nonce = registry.nonces(supplier);
        bytes memory signature = _sign(
            SUPPLIER_PK,
            BATCH_ID,
            bytes32(0),
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.Created),
            nonce,
            deadline
        );

        vm.expectRevert(BatchRegistry.InvalidProof.selector);
        _record(
            signature,
            BATCH_ID,
            bytes32(0),
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.Created),
            nonce,
            deadline
        );
    }

    function test_RevertWhen_RecreatingExistingBatch() public {
        _recordNext(SUPPLIER_PK, BatchRegistry.BatchStatus.Created);

        uint256 nonce = registry.nonces(supplier);
        bytes memory signature = _sign(
            SUPPLIER_PK,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.Created),
            nonce,
            deadline
        );

        vm.expectRevert(
            abi.encodeWithSelector(
                BatchRegistry.InvalidTransition.selector,
                BatchRegistry.BatchStatus.Created,
                BatchRegistry.BatchStatus.Created
            )
        );
        _record(
            signature,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            uint8(BatchRegistry.BatchStatus.Created),
            nonce,
            deadline
        );
    }

    function test_RevertWhen_StatusOutOfRange() public {
        uint256 nonce = registry.nonces(supplier);
        uint8 invalidStatus = 4;
        bytes memory signature = _sign(
            SUPPLIER_PK,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            invalidStatus,
            nonce,
            deadline
        );

        vm.expectRevert(
            abi.encodeWithSelector(BatchRegistry.InvalidStatus.selector, invalidStatus)
        );
        _record(
            signature,
            BATCH_ID,
            MERKLE_ROOT,
            DOC_HASH,
            invalidStatus,
            nonce,
            deadline
        );
    }
}
