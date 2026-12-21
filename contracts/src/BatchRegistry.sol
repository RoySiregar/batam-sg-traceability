// SPDX-License-Identifier: MIT
pragma solidity ^0.8.24;

import {AccessControl} from "@openzeppelin/contracts/access/AccessControl.sol";
import {EIP712} from "@openzeppelin/contracts/utils/cryptography/EIP712.sol";
import {ECDSA} from "@openzeppelin/contracts/utils/cryptography/ECDSA.sol";

/// @title BatchRegistry
/// @notice Anchors cryptographic integrity proofs and lifecycle transitions for cross-border batches.
/// @dev Heavy documents, raw metadata, and audit records stay off-chain. Only hashes/roots and
///      state transitions are written here. EIP-712 signatures authorize each transition.
contract BatchRegistry is AccessControl, EIP712 {
    enum BatchStatus {
        Created,
        QCPassed,
        ExportCleared,
        Delivered
    }

    struct BatchCheckpoint {
        bytes32 merkleRoot;
        bytes32 docHash;
        BatchStatus status;
        address actor;
        uint64 timestamp;
    }

    bytes32 public constant SUPPLIER_ROLE = keccak256("SUPPLIER_ROLE");
    bytes32 public constant QC_ROLE = keccak256("QC_ROLE");
    bytes32 public constant BUYER_ROLE = keccak256("BUYER_ROLE");

    /// @dev nonce + deadline are part of the signed EIP-712 payload for replay/expiry protection.
    bytes32 public constant CHECKPOINT_TYPEHASH = keccak256(
        "Checkpoint(bytes32 batchId,bytes32 merkleRoot,bytes32 docHash,uint8 status,uint256 nonce,uint256 deadline)"
    );

    mapping(bytes32 => BatchCheckpoint) private _checkpoints;

    /// @notice Sequential nonce per signer. Frontend/backend must read this before signing.
    mapping(address => uint256) public nonces;

    event CheckpointRecorded(
        bytes32 indexed batchId,
        BatchStatus indexed status,
        bytes32 merkleRoot,
        bytes32 docHash,
        address indexed actor,
        uint256 nonce,
        uint256 timestamp
    );

    event SettlementEligible(bytes32 indexed batchId, address indexed buyer);

    error InvalidBatchId();
    error InvalidProof();
    error InvalidStatus(uint8 status);
    error InvalidTransition(BatchStatus current, BatchStatus next);
    error UnauthorizedSigner(address signer, bytes32 requiredRole);
    error SignatureExpired(uint256 deadline);
    error InvalidNonce(uint256 provided, uint256 expected);
    error InvalidSignature();

    constructor() EIP712("BatchRegistry", "1") {
        _grantRole(DEFAULT_ADMIN_ROLE, msg.sender);
    }

    /// @notice Returns the latest checkpoint for a batch (zeroed if it does not exist).
    function checkpointOf(bytes32 batchId) external view returns (BatchCheckpoint memory) {
        return _checkpoints[batchId];
    }

    function exists(bytes32 batchId) external view returns (bool) {
        return _checkpoints[batchId].timestamp != 0;
    }

    /// @notice EIP-712 domain separator, exposed for clients/tests.
    function domainSeparator() external view returns (bytes32) {
        return _domainSeparatorV4();
    }

    /// @notice Hash of the EIP-712 Checkpoint payload. Sign this digest via eth_signTypedData.
    function hashCheckpoint(
        bytes32 batchId,
        bytes32 merkleRoot,
        bytes32 docHash,
        uint8 status,
        uint256 nonce,
        uint256 deadline
    ) public view returns (bytes32) {
        return
            _hashTypedDataV4(
                keccak256(
                    abi.encode(
                        CHECKPOINT_TYPEHASH,
                        batchId,
                        merkleRoot,
                        docHash,
                        status,
                        nonce,
                        deadline
                    )
                )
            );
    }

    /// @notice Record a lifecycle checkpoint authorized by an EIP-712 signature.
    /// @dev The caller may be a relayer; authorization comes from the recovered signer's role.
    ///      `nonce` and `deadline` are explicit so the contract can rebuild and verify the digest.
    function recordCheckpoint(
        bytes32 batchId,
        bytes32 merkleRoot,
        bytes32 docHash,
        uint8 status,
        uint256 nonce,
        uint256 deadline,
        bytes calldata signature
    ) external {
        if (batchId == bytes32(0)) revert InvalidBatchId();
        if (merkleRoot == bytes32(0) || docHash == bytes32(0)) revert InvalidProof();
        if (status > uint8(BatchStatus.Delivered)) revert InvalidStatus(status);
        if (block.timestamp > deadline) revert SignatureExpired(deadline);

        BatchStatus nextStatus = BatchStatus(status);
        bytes32 digest = hashCheckpoint(batchId, merkleRoot, docHash, status, nonce, deadline);
        address signer = ECDSA.recover(digest, signature);
        if (signer == address(0)) revert InvalidSignature();

        bytes32 requiredRole = _requiredRole(nextStatus);
        if (!hasRole(requiredRole, signer)) revert UnauthorizedSigner(signer, requiredRole);

        uint256 expectedNonce = nonces[signer];
        if (nonce != expectedNonce) revert InvalidNonce(nonce, expectedNonce);

        BatchCheckpoint storage current = _checkpoints[batchId];
        if (nextStatus == BatchStatus.Created) {
            if (current.timestamp != 0) revert InvalidTransition(current.status, nextStatus);
        } else {
            if (current.timestamp == 0) {
                revert InvalidTransition(BatchStatus.Created, nextStatus);
            }
            if (uint8(current.status) + 1 != status) {
                revert InvalidTransition(current.status, nextStatus);
            }
        }

        nonces[signer] = expectedNonce + 1;

        _checkpoints[batchId] = BatchCheckpoint({
            merkleRoot: merkleRoot,
            docHash: docHash,
            status: nextStatus,
            actor: signer,
            timestamp: uint64(block.timestamp)
        });

        emit CheckpointRecorded(
            batchId,
            nextStatus,
            merkleRoot,
            docHash,
            signer,
            nonce,
            block.timestamp
        );

        if (nextStatus == BatchStatus.Delivered) {
            emit SettlementEligible(batchId, signer);
        }
    }

    /// @dev MVP role mapping:
    ///      - Created / ExportCleared: SUPPLIER_ROLE (exporter clears export)
    ///      - QCPassed: QC_ROLE
    ///      - Delivered: BUYER_ROLE
    function _requiredRole(BatchStatus status) internal pure returns (bytes32) {
        if (status == BatchStatus.QCPassed) return QC_ROLE;
        if (status == BatchStatus.Delivered) return BUYER_ROLE;
        return SUPPLIER_ROLE;
    }
}
